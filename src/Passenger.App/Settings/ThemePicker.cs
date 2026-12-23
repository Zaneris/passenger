using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Theme;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>A theme or a code colour scheme by its source and name, or null for Passenger's own (the theme's own colours),
/// chosen from what every source lists (<see cref="ThemePicker"/>).</summary>
public sealed class ThemeSetting(bool code, Func<AppSettings, SourcedTheme?> get, Func<AppSettings, SourcedTheme?, AppSettings> set, SettingRow row) : Setting(row)
{
    /// <summary>Whether it chooses the code's colours rather than the theme.</summary>
    public bool Code => code;

    public SourcedTheme? Get(AppSettings settings) => get(settings);

    public AppSettings Set(AppSettings settings, SourcedTheme? theme) => set(settings, theme);

    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change) => new ThemePicker(this, () => now, change);

    public override AppSettings Clamp(AppSettings settings) => settings;

    public override AppSettings Other(AppSettings settings) => set(settings, get(settings) is null ? new SourcedTheme(ThemeSource.BuiltIn.Name, "Other") : null);
}

/// <summary>A theme's or a code colour scheme's drop-down: Passenger's own first, then each source's by name with the source
/// after it, Passenger's themes repository first, then the person's sources and the files they added. Before a source is
/// read it lists what is kept from it; opened, it reads each source not read yet in this process, saying which it reads and
/// why one could not be. A choice from a source is kept as it is chosen, so the preview and every later start draw it
/// without the source; Add from File reads a file of the person's (a Passenger theme, a VS Code theme's JSON or a .vsix),
/// says why one is refused and changes nothing then. Its list is made from what was read off the window's thread, once for
/// each read that lands however many land in a turn.</summary>
public sealed class ThemePicker : StackPanel
{
    private readonly ThemeSetting setting;
    private readonly Func<AppSettings> working;
    private readonly Action<Func<AppSettings, AppSettings>> change;
    private readonly TextBlock reading = new WrappingWords { Classes = { StyleClasses.Muted }, MaxWidth = OptionRow.EditorWidth, HorizontalAlignment = HorizontalAlignment.Left };

    /// <summary>What it says of a choice its source's main branch holds in a copy this Passenger refuses.</summary>
    private readonly TextBlock older = new WrappingWords { Classes = { StyleClasses.Muted }, MaxWidth = OptionRow.EditorWidth, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock problems = new WrappingWords { Classes = { StyleClasses.Error }, MaxWidth = OptionRow.EditorWidth, HorizontalAlignment = HorizontalAlignment.Left };
    private bool filling;
    private Words? said;

    /// <summary>The listing's version (<see cref="ThemeListing.Version"/>) the list was last made at.</summary>
    private int filledAt = -1;

    /// <summary>Whether the list is to be made again once the turn is over.</summary>
    private bool fillAsked;

    public ThemePicker(ThemeSetting setting, Func<AppSettings> working, Action<Func<AppSettings, AppSettings>> change)
    {
        this.setting = setting;
        this.working = working;
        this.change = change;
        Spacing = Gaps.Tight;
        Box[ShownWords.NameProperty] = setting.Row?.Label;
        ReusedRows.Use(Box, () =>
        {
            TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
            TextBlock source = new() { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = PathTrimming.LastNames };
            return new ShrinkingRow { Spacing = Gaps.Normal, Children = { name, source } }.Showing<Choice>(choice =>
            {
                ShownWords.Set(name, TextBlock.TextProperty, choice.Name);
                ShownWords.Set(source, TextBlock.TextProperty, choice.Source);
            });
        });
        Box.DropDownOpened += (_, _) =>
        {
            ThemeListing.Look(Sources());
            LookKept();
        };
        Box.SelectionChanged += (_, _) =>
        {
            if (!filling && Box.SelectedItem is Choice choice)
            {
                IdeErrors.Observe(ChooseAsync(choice));
            }
        };
        AddFile.Click += (_, _) => IdeErrors.Observe(PickFileAsync());
        // As wide as a form's other drop-downs where there is room, narrower where not.
        NarrowingField choosing = new(Box, AddFile);
        choosing.Bind(NarrowingField.MostProperty, this.GetResourceObservable(TokenKeys.DropDownWidth));
        Children.Add(choosing);
        Children.Add(reading);
        Children.Add(older);
        Children.Add(problems);
        AttachedToVisualTree += (_, _) =>
        {
            ThemeListing.Changed += SourcesRead;
            if (filledAt != ThemeListing.Version)
            {
                FillSoon();
            }
        };
        DetachedFromVisualTree += (_, _) => ThemeListing.Changed -= SourcesRead;
        Fill();
        LookKept();
    }

    /// <summary>The drop-down.</summary>
    public ComboBox Box { get; } = new() { MaxDropDownHeight = 360 };

    /// <summary>Add from File…: a theme or code colour scheme file of the person's, kept as added and chosen.</summary>
    public Button AddFile { get; } = new() { [ShownWords.ContentProperty] = SettingsWords.AddFromFile };

    /// <summary>The names listed, each with its source after it where it has one, in order.</summary>
    public IReadOnlyList<string> Listed => [.. (Box.ItemsSource as IEnumerable<Choice> ?? []).Select(c => c.Source is null ? c.Name.Shown : $"{c.Name.Shown} ({c.Source.Shown})")];

    /// <summary>What it says of a source being read.</summary>
    public string? Reading => reading.IsVisible ? reading.Text : null;

    /// <summary>What it says of the choice taken from an older copy in its source's history; null for none.</summary>
    public string? Older => older.IsVisible ? older.Text : null;

    /// <summary>Why a source, a file it lists or a file added could not be read; null for nothing.</summary>
    public string? Problems => problems.IsVisible ? problems.Text : null;

    /// <summary>Chooses the listed theme of a name (and source, where two share it), as a click on it does.</summary>
    public void Choose(string name, string? source = null) =>
        Box.SelectedItem = (Box.ItemsSource as IEnumerable<Choice> ?? []).First(c => c.Name.Shown == name && (source is null || c.Source?.Shown == source));

    /// <summary>A file of the person's added as a theme or scheme and chosen, or why not, said under the drop-down: a
    /// Passenger theme file, a VS Code colour theme's JSON (the files it includes beside it), or a <c>.vsix</c>, each colour
    /// theme it contributes added and the first chosen; as a code colour scheme, a VS Code theme gives its token and
    /// semantic colours alone.</summary>
    public async Task<Words?> AddFileAsync(string path)
    {
        IReadOnlyDictionary<string, ThemeTokenKind> kinds = ThemeResources.Kinds;
        bool code = setting.Code;
        (List<string>? names, IReadOnlyList<Words> problems, Words? why) = await BackgroundWork.Run(async () =>
        {
            List<Added> added = [];
            List<Words> said = [];
            Words? refused = path.EndsWith(".vsix", StringComparison.OrdinalIgnoreCase) ? FromVsix(path, code, added, said)
                : await FromJsonAsync(path, code, kinds, added, said);
            refused ??= added.Select(a => a.Keep()).FirstOrDefault(w => w is not null);
            return (refused is null ? added.Select(a => a.Name).ToList() : null, (IReadOnlyList<Words>)said, refused);
        });
        if (names is not [string first, ..])
        {
            Say(why);
            return why;
        }
        Themes.Reload();
        await ThemeListing.LookKeptAsync([ThemeSource.Added]);
        Say(problems.Count == 0 ? null : problems.Aggregate(SettingsWords.LineThenLine));
        change(s => setting.Set(s, new SourcedTheme(ThemeSource.Added.Name, first)));
        Fill();
        return null;
    }

    /// <summary>A theme added from a file: its name, and its keeping, with what it was read with, once every file read.</summary>
    private sealed record Added(string Name, Func<Words?> Keep);

    /// <summary>Every colour theme a .vsix contributes, each a theme over it kept with its files; why not where none reads.</summary>
    private static Words? FromVsix(string path, bool code, List<Added> added, List<Words> said)
    {
        (byte[]? bytes, Words? unread) = ThemeSourceReads.FromFile(path, VsCodeThemes.MostVsixBytes);
        if (bytes is null)
        {
            return unread;
        }
        if (VsCodeThemes.Vsix(bytes, out Words? unzipped) is not { } files)
        {
            return ThemeWords.AddedFileRefused(path, unzipped ?? Words.Verbatim(string.Empty));
        }
        ThemeRead<VsCodeExtension> manifest = VsCodeThemes.ReadManifest(Words.Verbatim(VsCodeThemes.Manifest), files(VsCodeThemes.Manifest).Bytes);
        if (manifest.Read is not { } extension)
        {
            return ThemeWords.AddedFileRefused(path, manifest.Refused ?? Words.Verbatim(string.Empty));
        }
        if (extension.Themes.Count == 0)
        {
            return ThemeWords.VsixNoColourTheme(path);
        }
        foreach (VsCodeContribution theme in extension.Themes)
        {
            (VsCodeTaken? taken, Words? why) = VsCodeThemes.FromVsix(bytes, theme.Label);
            if (taken is null)
            {
                said.Add(ThemeWords.VsixThemeRefused(theme.Label, path, why ?? Words.Verbatim(string.Empty)));
                continue;
            }
            said.AddRange(taken.Problems);
            string name = ThemeFiles.NameOf(theme.Label);
            // Pinned at the file's version, so Refresh keeps what the person added rather than taking Open VSX's newest.
            VsCodeBase based = new(extension.Id, theme.Label, extension.Version);
            added.Add(new Added(name, () => KeptThemes.KeepOver(ThemeSource.Added, code, name, based, taken.Files)));
        }
        return added.Count > 0 ? null : said.Count == 0 ? Words.Verbatim(string.Empty) : said.Aggregate(SettingsWords.LineThenLine);
    }

    /// <summary>A Passenger theme file with the pictures and VS Code theme it names beside it, or a VS Code theme's JSON with
    /// the files it includes, kept as a theme over it; why not where it cannot be read.</summary>
    private static async Task<Words?> FromJsonAsync(string path, bool code, IReadOnlyDictionary<string, ThemeTokenKind> kinds, List<Added> added, List<Words> said)
    {
        (byte[]? found, Words? unread) = ThemeSourceReads.FromFile(path);
        if (found is null)
        {
            return unread;
        }
        if (VsCodeThemes.IsVsCode(found))
        {
            Dictionary<string, byte[]> read = new(StringComparer.Ordinal);
            ThemeRead<VsCodeTheme> vs = VsCodeThemes.ReadTheme(Path.GetFileName(path), null, null, file =>
            {
                (byte[]? bytes, Words? why) = ThemeSourceReads.BesideFile(path, file);
                if (bytes is not null)
                {
                    read[file] = bytes;
                }
                return (bytes, why);
            });
            if (vs.Read is not { } theme)
            {
                return ThemeWords.AddedFileRefused(path, vs.Refused ?? Words.Verbatim(string.Empty));
            }
            said.AddRange(vs.Problems);
            string name = ThemeFiles.NameOf(theme.Name);
            VsCodeBase over = new(null, null, null, Path.GetFileName(path));
            added.Add(new Added(name, () => KeptThemes.KeepOver(ThemeSource.Added, code, name, over, read)));
            return null;
        }
        ThemeRead<ThemeFile> own = code ? ThemeFiles.ReadCodeColours(path, found, kinds) : ThemeFiles.ReadTheme(path, found, kinds);
        if (own.Read is not { } whole)
        {
            return own.Refused;
        }
        (Dictionary<string, byte[]> beside, Words? unseen) = await ThemeImages.ReadAsync(whole, image => Task.FromResult(ThemeSourceReads.BesideFile(path, image)));
        (Dictionary<string, byte[]> based, Words? unbased) = await VsCodeBases.BesideAsync(whole, file => Task.FromResult(ThemeSourceReads.BesideFile(path, file)));
        (Dictionary<string, byte[]> icons, Words? undrawn) = await VsCodeIconSets.BesideAsync(whole, file => Task.FromResult(ThemeSourceReads.BesideFile(path, file)));
        foreach ((string file, byte[] bytes) in based.Concat(icons))
        {
            beside[file] = bytes;
        }
        IReadOnlyDictionary<string, byte[]> fetched = new Dictionary<string, byte[]>();
        if (whole.Base is { Id: not null } wanted)
        {
            (VsCodeTaken? taken, Words? why) = await VsCodeBases.FetchAsync(wanted, CancellationToken.None);
            if (taken is null)
            {
                return why;
            }
            fetched = taken.Files;
        }
        // Each file icon theme by an extension's id is fetched now, so the theme draws its icons once added.
        List<(VsCodeBase Wanted, IReadOnlyDictionary<string, byte[]> Files)> drawn = [];
        foreach (VsCodeBase iconTheme in whole.IconThemes.Where(i => i.Id is not null))
        {
            (VsCodeIconTaken? taken, Words? why) = await VsCodeIconSets.FetchAsync(iconTheme, CancellationToken.None);
            if (taken is null)
            {
                return why;
            }
            said.AddRange(taken.Problems);
            drawn.Add((iconTheme, taken.Files));
        }
        said.AddRange(own.Problems);
        added.Add(new Added(whole.Name, () => KeptThemes.KeepBase(ThemeSource.Added, code, whole.Name, fetched)
            ?? drawn.Select(d => KeptThemes.KeepUnder(ThemeSource.Added, code, whole.Name, VsCodeIconSets.KeptUnder(d.Wanted), d.Files)).FirstOrDefault(w => w is not null)
            ?? KeptThemes.Keep(ThemeSource.Added, code, whole.Name, found, beside)));
        return unseen ?? unbased ?? undrawn;
    }

    private async Task PickFileAsync()
    {
        if (await Pickers.FileAsync(this, setting.Code ? SettingsWords.AddCodeColourScheme : SettingsWords.AddTheme,
            types: [Pickers.Type(SettingsWords.ThemeFileTypes, ["*.json", "*.vsix"])]) is { } path)
        {
            await AddFileAsync(path);
        }
    }

    /// <summary>The sources listed: Passenger's themes repository, then the person's.</summary>
    private IEnumerable<ThemeSource> Sources() =>
        [ThemeSource.Repository, .. working().ThemeSources.Select(s => ThemeSource.Of(s, out _)).OfType<ThemeSource>()];

    /// <summary>The sources a theme may be kept from: those listed, the files added and Open VSX.</summary>
    private IEnumerable<ThemeSource> KeptSources() => Sources().Append(ThemeSource.Added).Append(ThemeSource.OpenVsx);

    /// <summary>What is kept from each source looked at again off the window's thread, the list made again as it lands where
    /// anything came, went or changed.</summary>
    private void LookKept() => IdeErrors.Observe(ThemeListing.LookKeptAsync(KeptSources()));

    private async Task ChooseAsync(Choice choice)
    {
        if (choice is { Value: { } theme, Listed: { Bytes: not null } listed } && theme.From is { } source && !KeptThemes.Holds(source, setting.Code, theme.Name))
        {
            Words? why = await ThemeListing.KeepAsync(listed, theme.Name);
            if (why is not null)
            {
                Say(why);
                Fill();
                return;
            }
        }
        // Changed before the list is made again, which chooses the row the settings name.
        change(s => setting.Set(s, choice.Value));
        Say(null);
    }

    /// <summary>The list made again, as the sources listed changed, and what is kept from them looked at again.</summary>
    public void Refill()
    {
        Fill();
        LookKept();
    }

    private void SourcesRead(object? sender, EventArgs args) => FillSoon();

    /// <summary>The list made again once the turn is over, however many reads land in it.</summary>
    private void FillSoon()
    {
        if (fillAsked)
        {
            return;
        }
        fillAsked = true;
        UiThread.Post(() =>
        {
            fillAsked = false;
            Fill();
        });
    }

    private void Say(Words? why)
    {
        said = why;
        Fill();
    }

    /// <summary>Why a source could not be read, naming it once: a folder that is gone is said so alone, as its why names it.</summary>
    public static Words Unread(ThemeSource source, Words why) => why == ThemeWords.NoFolderHere(source.Name) ? why : SettingsWords.SourceUnread(source.Shown, why);

    /// <summary>The list as the sources stand: each read one's, else what is kept from it, the chosen one always.</summary>
    private void Fill()
    {
        filledAt = ThemeListing.Version;
        bool code = setting.Code;
        SourcedTheme? chosen = setting.Get(working());
        List<Choice> choices = [new(null, code ? SettingsWords.SameAsTheme : Words.Verbatim(ThemeSource.Own), null, null)];
        List<Words> refused = [];
        List<Words> underWay = [];
        SourceRead builtIn = BuiltInThemes.Listed(ThemeResources.Kinds);
        Add(ThemeSource.BuiltIn, builtIn.Listed);
        foreach (ThemeSource source in KeptSources())
        {
            if (ThemeListing.IsReading(source))
            {
                underWay.Add(source.Shown);
            }
            if (ThemeListing.Read(source) is { } read)
            {
                if (read.Refused is { } why)
                {
                    refused.Add(Unread(source, why));
                }
                refused.AddRange(read.Listed.Where(l => l.Code == code && l.Read.Refused is not null).Select(l => l.Read.Refused!));
                refused.AddRange(read.HeldBack);
                Add(source, read.Listed);
            }
            foreach (ThemeFile kept in ThemeListing.Kept(source, code))
            {
                Add(source, [], kept.Name);
            }
        }
        if (chosen is not null && !choices.Any(c => c.Value == chosen))
        {
            // Not said to be unkept before what is kept from its source was read.
            bool unkept = chosen.From is not { } from || from == ThemeSource.BuiltIn || ThemeListing.KnowsKept(from);
            choices.Add(new(chosen, Words.Verbatim(chosen.Name), unkept ? SettingsWords.NotKeptYet(chosen.From?.Shown ?? Words.Verbatim(chosen.Source)) : chosen.From!.Shown, null));
        }
        filling = true;
        Box.ItemsSource = choices;
        Box.SelectedIndex = Math.Max(0, choices.FindIndex(c => c.Value == chosen));
        filling = false;
        ShownWords.Set(reading, TextBlock.TextProperty, underWay.Count == 0 ? null : SettingsWords.ReadingSources(underWay.Aggregate(Clauses.Beside)));
        reading.IsVisible = underWay.Count > 0;
        // The choice's source as last read holds it in a copy from its history.
        Words? fromHistory = chosen is { From: { } its } && ThemeListing.Read(its)?.Listed.FirstOrDefault(l => l.Code == code && l.Read.Read?.Name == chosen.Name) is { Copy: { } copy }
            ? SettingsWords.OlderCopyInUse(chosen.Name, Moments.Words(copy.When, MomentParts.Day)) : null;
        ShownWords.Set(older, TextBlock.TextProperty, fromHistory);
        older.IsVisible = fromHistory is not null;
        Words[] lines = [.. (said is null ? [] : new[] { said }), .. refused];
        ShownWords.Set(problems, TextBlock.TextProperty, lines.Length == 0 ? null : lines.Aggregate(SettingsWords.LineThenLine));
        problems.IsVisible = lines.Length > 0;

        void Add(ThemeSource source, IEnumerable<ListedTheme> listed, string? kept = null)
        {
            foreach (string name in kept is null ? listed.Where(l => l.Code == code).Select(l => l.Read.Read?.Name).OfType<string>() : [kept])
            {
                SourcedTheme value = new(source.Name, name);
                if (!choices.Any(c => c.Value == value))
                {
                    choices.Add(new(value, Words.Verbatim(name), source == ThemeSource.BuiltIn ? null : source.Shown, listed.FirstOrDefault(l => l.Code == code && l.Read.Read?.Name == name)));
                }
            }
        }
    }

    /// <summary>A row of the list: what it sets (null for Passenger's own), its name, its source as shown (none for
    /// Passenger's own themes), and its file as read from the source, kept as it is chosen.</summary>
    private sealed record Choice(SourcedTheme? Value, Words Name, Words? Source, ListedTheme? Listed)
    {
        public override string ToString() => Name.Shown;
    }
}
