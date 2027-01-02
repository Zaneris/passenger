using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;

namespace Passenger.App.Settings;

/// <summary>Where a setting's own row stands in Settings and what finds it: its page, its label, the words a search
/// matches beside those, and a note under its editor where what it does needs saying. Its label, search words and note are
/// words said in the person's language; their English names the row wherever code and agents name it.</summary>
public sealed record SettingRow(string Page, Words Label, Words Searched, Words? Note = null)
{
    /// <summary>Whether its row takes effect under the settings as they stand, and why not where not: a row another greys
    /// while it is off (a line length while wrapping is off).</summary>
    public SettingWhen? When { get; init; }

    /// <summary>The .editorconfig keys that say over it for the files they are set for, which its note names and under
    /// which Settings says what the open folder's .editorconfig files set.</summary>
    public EditorConfigOver? Over { get; init; }

    /// <summary>The note as Settings shows it: its own words, then the keys that say over it.</summary>
    public Words? NoteShown => Over is null ? Note : Note is null ? Over.Words : SettingsWords.NoteThenOver(Note, Over.Words);
}

/// <summary>What a row takes effect under, and the words said on it while it does not.</summary>
public sealed record SettingWhen(Func<AppSettings, bool> Holds, Words Why);

/// <summary>The .editorconfig keys a file's .editorconfig says over a row's setting by, for <paramref name="Files"/>'
/// files (null for every file); <see cref="Aliases"/> are read as well, under names the row's note leaves out.</summary>
public sealed record EditorConfigOver(IReadOnlyList<string> Keys, Language? Files = null)
{
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>What the row's note says of them.</summary>
    public Words Words => SettingsWords.EditorConfigSaysOver(Plural.Either(Passenger.Core.Words.Names(Keys)));

    /// <summary>What a file's .editorconfig sets of them, as "key = value", where it sets one; null where it sets none.</summary>
    public string? SetIn(Func<string, string?> conventions) =>
        Keys.Concat(Aliases).Select(k => conventions(k) is { } value ? $"{k} = {value}" : null).FirstOrDefault(s => s is not null);

    /// <summary>Whether a key (as an .editorconfig's reader lowers it) is one of them.</summary>
    public bool Names(string key) => Keys.Contains(key, StringComparer.Ordinal) || Aliases.Contains(key, StringComparer.Ordinal);
}

/// <summary>A setting of one value, declared once in <see cref="Declared"/>: how it is read and written, what it allows (a
/// number's range, an enum's values) and its own row in Settings, where it has one. Its editor and its clamp come from
/// here; a row that edits two settings, a radio group or one that follows another setting is the dialog's, built round
/// the editor made here where one fits.</summary>
public abstract class Setting
{
    protected Setting(SettingRow? row)
    {
        Row = row;
        Declared.All.Add(this);
    }

    public SettingRow? Row { get; }

    /// <summary>The control that edits it, showing its value in <paramref name="now"/>; each edit goes through
    /// <paramref name="change"/>.</summary>
    public abstract Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change);

    /// <summary>The settings with this one brought into what it allows.</summary>
    public abstract AppSettings Clamp(AppSettings settings);

    /// <summary>Why a change from <paramref name="was"/> to <paramref name="now"/> gives this setting a value Settings
    /// refuses, naming the setting; null where it leaves the value be or the new one is allowed.</summary>
    public virtual string? Refused(AppSettings was, AppSettings now) => null;

    /// <summary>Why Settings refuses this setting's value in <paramref name="settings"/>, in the person's words, which its
    /// row says under its editor (<see cref="OptionRow.Refusal"/>), a value kept so too; null where it takes it. A change
    /// to such a value is <see cref="Refused"/>.</summary>
    public virtual Words? RefusalOf(AppSettings settings) => null;

    /// <summary>The settings with this one's value as it stands in force where a theme gives it and the person gave none.</summary>
    public virtual AppSettings FilledIn(AppSettings settings) => settings;

    /// <summary>The settings with this one at another value it takes, which tells what it is kept as (<see cref="Member"/>).</summary>
    public abstract AppSettings Other(AppSettings settings);

    /// <summary>The values an .editorconfig key saying over it takes (<see cref="SettingRow.Over"/>) where they are few, as
    /// its reader takes them; none for a number's or a text's.</summary>
    public virtual IReadOnlyList<string> EditorConfigValues => [];

    /// <summary>Its name in settings.json, as the agents' settings tool names it: the member <see cref="Other"/> changes.</summary>
    public string Member => member ??= MemberPath.Split('.')[0];

    private string? member;

    /// <summary>Where settings.json keeps it, a member of an object after a dot ("xamlFormat.attributeStyle").</summary>
    public string MemberPath => memberPath ??= SettingMembers.Changed(new AppSettings(), Other(new AppSettings()))[0];

    private string? memberPath;
}

/// <summary>A setting on or off, edited by a check box; one that <paramref name="follows"/> something while the person set
/// none shows what that gives, and a tick put back before it is kept leaves it unset.</summary>
public sealed class ToggleSetting(Func<AppSettings, bool> get, Func<AppSettings, bool, AppSettings> set, SettingRow? row = null,
    (Func<AppSettings, bool> Given, Func<AppSettings, AppSettings> Unset)? follows = null) : Setting(row)
{
    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        CheckBox box = new() { IsChecked = get(now) };
        box.IsCheckedChanged += (_, _) =>
        {
            bool on = box.IsChecked == true;
            change(s => follows is { } followed && !followed.Given(now) && on == get(now) ? followed.Unset(s) : set(s, on));
        };
        return box;
    }

    public override AppSettings Clamp(AppSettings settings) => settings;

    public override AppSettings FilledIn(AppSettings settings) => follows is { } followed && !followed.Given(settings) ? set(settings, get(settings)) : settings;

    public override AppSettings Other(AppSettings settings) => set(settings, !get(settings));

    public override IReadOnlyList<string> EditorConfigValues => ["true", "false"];

    /// <summary>Whether it is on in <paramref name="settings"/>.</summary>
    public bool Of(AppSettings settings) => get(settings);

    /// <summary>The settings with it turned on or off.</summary>
    public AppSettings With(AppSettings settings, bool on) => set(settings, on);
}

/// <summary>A number held between <paramref name="min"/> and <paramref name="max"/>, edited by a spin box in steps of
/// <paramref name="step"/>, its unit after it where it has one; one that may be left unset (<paramref name="given"/> false)
/// shows the value in force and stays unset until changed.</summary>
public sealed class NumberSetting(Func<AppSettings, double> get, Func<AppSettings, double, AppSettings> set, double min, double max, double step,
    SettingRow? row = null, Words? unit = null, Func<AppSettings, bool>? given = null, Func<AppSettings, Words?>? refused = null,
    (Words Words, Func<AppSettings, AppSettings> Unset)? same = null) : Setting(row)
{
    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change) =>
        same is { } follows && given is not null ? Following(now, change, follows) : unit is null ? Box(now, change) : WithUnit(Box(now, change), unit);

    /// <summary>The box beside a check of <paramref name="follows"/>'s words, which, checked, gives the value back to what it
    /// follows where none is given, the box greyed showing that value; unchecked, the value shown is given.</summary>
    private NarrowingField Following(AppSettings now, Action<Func<AppSettings, AppSettings>> change, (Words Words, Func<AppSettings, AppSettings> Unset) follows)
    {
        NumericUpDown box = Box(now, change);
        CheckBox check = new() { [ShownWords.ContentProperty] = follows.Words, IsChecked = !given!(now), VerticalAlignment = VerticalAlignment.Center };
        box.IsEnabled = !check.IsChecked.Value;
        check.IsCheckedChanged += (_, _) =>
        {
            bool following = check.IsChecked == true;
            box.IsEnabled = !following;
            change(s => following ? follows.Unset(s) : set(s, get(s)));
        };
        return new NarrowingField(box, check) { Most = OptionRow.NumberWidth };
    }

    /// <summary>A number box with its unit after it, the box as wide as a number's where there is room.</summary>
    public static NarrowingField WithUnit(NumericUpDown box, Words unit) =>
        new(box, new TextBlock { [ShownWords.TextProperty] = unit, VerticalAlignment = VerticalAlignment.Center }) { Most = OptionRow.NumberWidth };

    /// <summary>The spin box alone, for a row the dialog builds round it.</summary>
    public NumericUpDown Box(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        NumericUpDown number = NumberBoxes.Counting(new NumericUpDown
        {
            Value = (decimal)get(now), Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)step, MaxWidth = OptionRow.NumberWidth,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        }, places: step < 1 ? 1 : 0);
        // A value not given is the theme's, where it gives one, until the box is given one.
        bool themes = given is not null && same is null && !given(now);
        bool following = false;
        number.ValueChanged += (_, e) =>
        {
            if (!following && e.NewValue is { } next)
            {
                themes = false;
                change(s => set(s, (double)next));
            }
        };
        if (themes)
        {
            Themes.FollowDefaults(number, () =>
            {
                if (themes)
                {
                    following = true;
                    number.Value = (decimal)get(now);
                    following = false;
                }
            });
        }
        return number;
    }

    public override AppSettings Clamp(AppSettings settings) =>
        given is not null && !given(settings) ? settings : set(settings, Math.Clamp(get(settings), min, max));

    public override AppSettings FilledIn(AppSettings settings) => given is not null && !given(settings) ? set(settings, get(settings)) : settings;

    public override AppSettings Other(AppSettings settings) => set(settings, get(settings) == min ? max : min);

    /// <summary>Why the value the settings come to with it changed is refused (<paramref name="refused"/>, which may weigh it
    /// against another setting's), naming the setting; null where it is left as it was or allowed.</summary>
    public override string? Refused(AppSettings was, AppSettings now) =>
        get(now) != get(was) && RefusalOf(now) is { } why ? $"{Row!.Label.English} ({SettingsDialog.PlaceOfPage(Row.Page)}): {why.English}" : null;

    public override Words? RefusalOf(AppSettings settings) => refused?.Invoke(settings);
}

/// <summary>A size chosen from a drop-down of <paramref name="sizes"/> (1.5 shown as 150%), from the least to the most: the
/// choice is made in a list that closes as it is made, so a size the window takes at once never moves what the pointer is
/// on. A size off the list (written by hand) is shown as one of its own and kept; any is held between the least and most,
/// and one below the least is refused saying <paramref name="belowLeast"/>, why the list goes no lower, where it says.</summary>
public sealed class SizeSetting(Func<AppSettings, double> get, Func<AppSettings, double, AppSettings> set, IReadOnlyList<double> sizes, SettingRow? row = null,
    Words? belowLeast = null) : Setting(row)
{
    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change) => Box(now, change);

    /// <summary>The drop-down alone, for a row the dialog builds round it.</summary>
    public ComboBox Box(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        double value = get(now);
        double[] offered = sizes.Contains(value) ? [.. sizes] : [.. sizes.Append(value).Order()];
        FormDropDown box = new()
        {
            ItemsSource = DropDown.Choices(offered.Select(Percent)),
            SelectedIndex = Array.IndexOf(offered, value),
        };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
            {
                change(s => set(s, offered[box.SelectedIndex]));
            }
        };
        return box;
    }

    /// <summary>A size as the list shows it: 1.25 as 125%.</summary>
    public static Words Percent(double size) => Numbers.PercentAtMost(size * 100, 1);

    public override AppSettings Clamp(AppSettings settings) => set(settings, Math.Clamp(get(settings), sizes[0], sizes[^1]));

    public override string? Refused(AppSettings was, AppSettings now) =>
        get(now) != get(was) && RefusalOf(now) is { } why
            ? $"{Row!.Label.English} {Percent(get(now)).English} ({SettingsDialog.PlaceOfPage(Row.Page)}) {why.English}"
            : null;

    public override Words? RefusalOf(AppSettings settings) => get(settings) < sizes[0] ? belowLeast : null;

    public override AppSettings Other(AppSettings settings) => set(settings, get(settings) == sizes[0] ? sizes[^1] : sizes[0]);

    /// <summary>The settings at the next size of the list above the one set (<paramref name="up"/>), or below it, a size off
    /// the list stepping to the nearest on that side; null where none is.</summary>
    public AppSettings? Stepped(AppSettings settings, bool up)
    {
        double now = get(settings);
        double[] beyond = [.. sizes.Where(size => up ? size > now : size < now)];
        return beyond.Length == 0 ? null : set(settings, up ? beyond.Min() : beyond.Max());
    }

    /// <summary>The settings at the size set by nobody.</summary>
    public AppSettings Unset(AppSettings settings) => set(settings, get(new AppSettings()));
}

/// <summary>One of an enum's values, edited by a drop-down of the names Settings gives them, in <paramref name="choices"/>'
/// order (the enum's own names where it gives none); a value this build does not know goes back to its default.</summary>
public sealed class ChoiceSetting<T> : Setting where T : struct, Enum
{
    private readonly Func<AppSettings, T> get;
    private readonly Func<AppSettings, T, AppSettings> set;
    private readonly IReadOnlyList<(T Value, Words Name)> choices;
    private readonly T fallback;

    public ChoiceSetting(Func<AppSettings, T> get, Func<AppSettings, T, AppSettings> set, IReadOnlyList<(T Value, Words Name)>? choices = null, SettingRow? row = null)
        : base(row)
    {
        this.get = get;
        this.set = set;
        this.choices = choices ?? [.. Enum.GetValues<T>().Select(v => (v, Words.Verbatim(v.ToString())))];
        fallback = get(new AppSettings());
    }

    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change) => Box(now, change);

    /// <summary>The drop-down alone, for a row the dialog builds round it.</summary>
    public ComboBox Box(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        T value = get(now);
        FormDropDown box = new()
        {
            ItemsSource = DropDown.Choices(choices.Select(c => c.Name)),
            SelectedIndex = choices.Select(c => c.Value).ToList().IndexOf(value),
        };
        box.SelectionChanged += (_, _) => change(s => set(s, choices[Math.Max(0, box.SelectedIndex)].Value));
        return box;
    }

    public override AppSettings Clamp(AppSettings settings) => Enum.IsDefined(get(settings)) ? settings : set(settings, fallback);

    public override AppSettings Other(AppSettings settings) =>
        set(settings, choices.Select(c => c.Value).FirstOrDefault(v => !EqualityComparer<T>.Default.Equals(v, get(settings))));

    /// <summary>Its values' names with their words parted by underscores (<c>do_not_touch</c>), which a reader taking a name
    /// with or without them takes.</summary>
    public override IReadOnlyList<string> EditorConfigValues => [.. choices.Select(c => Parted(c.Value.ToString()))];

    private static string Parted(string name)
    {
        System.Text.StringBuilder parted = new();
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
            {
                parted.Append('_');
            }
            parted.Append(char.ToLowerInvariant(name[i]));
        }
        return parted.ToString();
    }
}

/// <summary>One of an enum's values that a theme may give and the person's own choice wins over, edited by a drop-down: its
/// first choice follows the theme (naming what that gives now), then the values by the names Settings gives them. Left
/// unchosen it stays unset, and a value this build does not know follows the theme again.</summary>
public sealed class ThemedChoiceSetting<T>(Func<AppSettings, T?> own, Func<AppSettings, T> inForce, Func<AppSettings, T?, AppSettings> set,
    IReadOnlyList<(T Value, Words Name)> choices, SettingRow row) : Setting(row) where T : struct, Enum
{
    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        Words Themed() => SettingsWords.ThemeDefault(NameOf(inForce(set(now, null))));
        ComboBoxItem[] offered = DropDown.Choices([Themed(), .. choices.Select(c => c.Name)]);
        FormDropDown box = new()
        {
            ItemsSource = offered,
            SelectedIndex = own(now) is { } chosen ? 1 + choices.Select(c => c.Value).ToList().IndexOf(chosen) : 0,
        };
        Themes.FollowDefaults(box, () =>
        {
            ShownWords.SetContent(offered[0], Themed());
            box.SayChoices();
        });
        box.SelectionChanged += (_, _) => change(s => set(s, box.SelectedIndex > 0 ? choices[box.SelectedIndex - 1].Value : null));
        return box;
    }

    /// <summary>The name Settings gives a value.</summary>
    public Words NameOf(T value) => choices.FirstOrDefault(c => EqualityComparer<T>.Default.Equals(c.Value, value)).Name ?? Words.Verbatim(value.ToString());

    public override AppSettings Clamp(AppSettings settings) => own(settings) is { } chosen && !Enum.IsDefined(chosen) ? set(settings, null) : settings;

    public override AppSettings FilledIn(AppSettings settings) => own(settings) is null ? set(settings, inForce(settings)) : settings;

    public override AppSettings Other(AppSettings settings) => set(settings, own(settings) is null ? choices[0].Value : null);
}

/// <summary>Vim mode's Ctrl keys (<see cref="Vim.CtrlKeys"/>), each Vim mode's or the keymap's: the setting names those the
/// keymap takes by Vim's names ("&lt;C-v&gt;"), a space between each, edited by a drop-down per key naming what each side
/// does with it. A name that is none of the keys is refused, saying which there are; one read from settings.json is
/// passed over.</summary>
public sealed class VimKeysSetting(string property, Func<AppSettings, string> get, Func<AppSettings, string, AppSettings> set, SettingRow row) : Setting(row)
{
    /// <summary>The AppSettings property it reads.</summary>
    public string Property => property;

    /// <summary>The keys it gives, by Vim's names, in Settings' order.</summary>
    public static IReadOnlyList<string> Keys { get; } = [.. Vim.CtrlKeys.Select(k => k.Key)];

    /// <summary>The keys the keymap takes, of those it gives alone.</summary>
    public IReadOnlySet<string> Given(AppSettings settings) => Named(get(settings)).Where(Keys.Contains).ToHashSet(StringComparer.Ordinal);

    /// <summary>What a person presses for a key it gives: Ctrl and the key's letter.</summary>
    public static Keystroke StrokeOf(string key) =>
        VimKeys.CtrlLetter(key) is { } letter ? new(Avalonia.Input.Key.A + (letter - 'a'), Avalonia.Input.KeyModifiers.Control)
            : throw new ArgumentException($"{key} is no Ctrl key of Vim mode's", nameof(key));

    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change) => Box(now, change, _ => null);

    /// <summary>The rows alone, a key's keymap side naming what <paramref name="keymapDoes"/> says the keymap in force does
    /// with it (null to name nothing), for the dialog, which knows that keymap.</summary>
    public StackPanel Box(AppSettings now, Action<Func<AppSettings, AppSettings>> change, Func<Keystroke, Words?> keymapDoes)
    {
        StackPanel rows = new() { Spacing = Gaps.Tight };
        IReadOnlySet<string> given = Given(now);
        foreach ((string key, Words does) in Vim.CtrlKeys)
        {
            Keystroke stroke = StrokeOf(key);
            FormDropDown choice = new()
            {
                ItemsSource = DropDown.Choices([SettingsWords.VimSide(does), keymapDoes(stroke) is { } keymaps ? SettingsWords.KeymapSide(keymaps) : SettingsWords.KeymapSideAlone]),
                SelectedIndex = given.Contains(key) ? 1 : 0,
            };
            choice.SelectionChanged += (_, _) => change(s => set(s, Joined(Given(s), key, choice.SelectedIndex == 1)));
            choice[ShownWords.NameProperty] = KeyWords.Of(stroke);
            rows.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = Gaps.Normal,
                Children = { new TextBlock { [ShownWords.TextProperty] = KeyWords.Of(stroke), MinWidth = 56, VerticalAlignment = VerticalAlignment.Center }, choice },
            });
        }
        return rows;
    }

    /// <summary>What each key does on either side, as an agent is told it: "&lt;C-r&gt; (Vim mode: Redo; keymap: …)".</summary>
    public static string Described(Func<Keystroke, Words?> keymapDoes) =>
        string.Join(", ", Vim.CtrlKeys.Select(k => $"{k.Key} (Vim mode: {k.Does.English}; keymap: {keymapDoes(StrokeOf(k.Key))?.English ?? "its own"})"));

    public override AppSettings Clamp(AppSettings settings) =>
        Named(get(settings)) is var named && named.All(Keys.Contains) && named.Distinct(StringComparer.Ordinal).Count() == named.Length && get(settings) == string.Join(' ', named)
            ? settings
            : set(settings, string.Join(' ', named.Where(Keys.Contains).Distinct(StringComparer.Ordinal)));

    public override string? Refused(AppSettings was, AppSettings now) =>
        get(now) != get(was) && Unknown(now) is { } unknown
            ? $"{Row!.Label.English} ({SettingsDialog.PlaceOfPage(Row.Page)}) has no key {unknown}: its keys are {Plural.Listed(Keys)}, a space between each"
            : null;

    public override Words? RefusalOf(AppSettings settings) =>
        Unknown(settings) is { } unknown ? SettingsWords.VimKeyUnknown(Words.Code(unknown), Plural.Listed([.. Keys.Select(Words.Code)])) : null;

    /// <summary>The first key the settings name that is none of <see cref="Keys"/>; null where each is one.</summary>
    private string? Unknown(AppSettings settings) => Named(get(settings)).FirstOrDefault(k => !Keys.Contains(k));

    public override AppSettings Other(AppSettings settings) => set(settings, Joined(Given(settings), Keys[0], !Given(settings).Contains(Keys[0])));

    /// <summary>The keys given with <paramref name="key"/> given to the keymap or taken back, as the setting keeps them.</summary>
    private static string Joined(IReadOnlySet<string> given, string key, bool toKeymap) =>
        string.Join(' ', Keys.Where(k => k == key ? toKeymap : given.Contains(k)));

    private static string[] Named(string? keys) => (keys ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>A program to start and its arguments, written as one command line (<see cref="Run.CommandLine"/>), or null for
/// the one Passenger finds, <paramref name="found"/>'s (or the words saying none is), which an empty box shows once found off the UI thread; a line naming
/// no program (quotes round nothing) is refused, saying why under the box. Where it is given <paramref name="described"/>, what the line in force
/// runs (its version, say) is said under the box as it is typed, once found off the UI thread. Where it is given
/// <paramref name="offered"/>, the box is a drop-down listing the programs this machine has (its shells), found off the UI
/// thread, a line still typed in it.</summary>
public sealed class ProgramSetting(Func<AppSettings, string?> get, Func<AppSettings, string?, AppSettings> set, Func<Words> found, SettingRow row,
    Func<string?, Task<Words>>? described = null, Func<Task<IReadOnlyList<string>>>? offered = null) : Setting(row)
{
    /// <summary>Why a line naming no program is refused.</summary>
    private const string NamesNone = "names no program to start: the program's path comes first, its arguments after it";

    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        TextBox? box = offered is null ? new TextBox { Text = get(now) ?? string.Empty } : null;
        ComboBox? choices = offered is null ? null : new FormDropDown { IsEditable = true, Text = get(now) ?? string.Empty };
        Control line = (Control?)box ?? choices!;
        TextBlock runs = new WrappingWords { Classes = { StyleClasses.Muted }, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = described is not null };
        int asked = 0;
        IdeErrors.Observe(FoundAsync());
        Said();
        if (box is not null)
        {
            TypedText.Hear(box, Typed);
        }
        else
        {
            IdeErrors.Observe(OfferedAsync());
            choices!.PropertyChanged += (_, e) =>
            {
                if (e.Property == ComboBox.TextProperty)
                {
                    Typed();
                }
            };
        }
        return new StackPanel { Spacing = Gaps.Tight, MaxWidth = OptionRow.EditorWidth, Children = { line, runs } };

        string? Text() => box?.Text ?? choices!.Text;

        void Typed()
        {
            change(s => set(s, string.IsNullOrWhiteSpace(Text()) ? null : Text()!.Trim()));
            Said();
        }

        // The program an empty line runs, looked for off the window's thread: a search may walk every PATH folder.
        async Task FoundAsync() => ShownWords.Set(line, box is null ? ComboBox.PlaceholderTextProperty : TextBox.PlaceholderTextProperty, await BackgroundWork.Run(found));

        // The programs this machine has, found off the window's thread: a search may start a program (WSL's list).
        async Task OfferedAsync() => choices!.ItemsSource = await BackgroundWork.Run(() => offered!());

        // What the line runs, the last asked winning.
        async Task DescribeAsync(string? typed)
        {
            int mine = ++asked;
            Words words = await described!(typed);
            if (mine == asked)
            {
                ShownWords.Set(runs, TextBlock.TextProperty, words);
                runs.IsVisible = !words.IsEmpty;
            }
        }

        // What a line naming no program runs is nothing: its row says why it is refused instead.
        void Said()
        {
            runs.IsVisible = described is not null && !Run.CommandLine.NamesNoProgram(Text());
            if (runs.IsVisible)
            {
                IdeErrors.Observe(DescribeAsync(string.IsNullOrWhiteSpace(Text()) ? null : Text()!.Trim()));
            }
        }
    }

    public override AppSettings Clamp(AppSettings settings) => string.IsNullOrWhiteSpace(get(settings)) ? set(settings, null) : settings;

    public override AppSettings Other(AppSettings settings) => set(settings, get(settings) is null ? "program" : null);

    public override string? Refused(AppSettings was, AppSettings now) => get(now) is { } line && line != get(was) && RefusalOf(now) is not null
        ? $"{Row!.Label.English} {line.Trim()} ({SettingsDialog.PlaceOfPage(Row.Page)}) {NamesNone}"
        : null;

    public override Words? RefusalOf(AppSettings settings) => Run.CommandLine.NamesNoProgram(get(settings)) ? SettingsWords.ProgramNamesNone : null;
}

/// <summary>A text of parts with <paramref name="separator"/> between each (XAML's attribute groups), edited a part to a line
/// in a box of several lines <paramref name="height"/> high, where a line longer than the box scrolls into view rather than
/// being cut at its edge; kept with a space after each separator. A text <paramref name="refused"/> says why it will not
/// do is refused.</summary>
public sealed class LinesSetting(Func<AppSettings, string> get, Func<AppSettings, string, AppSettings> set, char separator, double height, SettingRow row,
    Func<AppSettings, Words?>? refused = null) : Setting(row)
{
    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        TextBox lines = new()
        {
            Text = string.Join('\n', Parts(get(now))), AcceptsReturn = true, MaxWidth = OptionRow.EditorWidth, Height = height,
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(lines, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        TypedText.Hear(lines, () => change(s => set(s, string.Join($"{separator} ", (lines.Text ?? string.Empty).Split('\n', Split)))));
        return lines;
    }

    public override AppSettings Clamp(AppSettings settings) => settings;

    public override AppSettings Other(AppSettings settings) => set(settings, $"{get(settings)}{separator} other");

    /// <summary>Why the text the settings come to with it changed is refused (<paramref name="refused"/>), naming the
    /// setting; null where it is left as it was or allowed.</summary>
    public override string? Refused(AppSettings was, AppSettings now) =>
        get(now) != get(was) && RefusalOf(now) is { } why ? $"{Row!.Label.English} ({SettingsDialog.PlaceOfPage(Row.Page)}): {why.English}" : null;

    public override Words? RefusalOf(AppSettings settings) => refused?.Invoke(settings);

    private const StringSplitOptions Split = StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries;

    private string[] Parts(string text) => text.Split(separator, Split);
}

/// <summary>A font family by name (<paramref name="property"/>'s), chosen from a drop-down of what <paramref name="fonts"/>
/// offers (the carried font, any choices of its own, the installed families it takes), each named in its own face, the
/// list filled once the installed ones are found off the UI thread; null for the first choice, <paramref name="none"/>'s
/// (the carried font where it names none). A name the fonts refuse is refused, saying why.</summary>
public sealed class FontSetting(string property, Func<AppSettings, string?> get, Func<AppSettings, string?, AppSettings> set, Words? none,
    FontChoices fonts, SettingRow row) : Setting(row)
{
    /// <summary>The AppSettings property it reads.</summary>
    public string Property => property;

    /// <summary>The names it takes, the carried font's first.</summary>
    public async Task<IReadOnlyList<string>> ChoicesAsync() => [.. Offered, .. await InstalledAsync()];

    /// <summary>The names it offers of its own: the carried font's, then its own choices (the system's UI font).</summary>
    public IReadOnlyList<string> Offered => [fonts.Carried, .. fonts.Own().Select(own => own.Name)];

    /// <summary>The installed families it takes, by name in order.</summary>
    public Task<IReadOnlyList<string>> InstalledAsync() => fonts.InstalledAsync();

    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        string? chosen = Trimmed(get(now));
        FormDropDown box = new() { Classes = { StyleClasses.Faces }, MaxDropDownHeight = 360 };
        ReusedRows.Use(box, () =>
        {
            TextBlock shown = new() { VerticalAlignment = VerticalAlignment.Center };
            return shown.Showing<Choice>(choice =>
            {
                ShownWords.SetText(shown, choice.Shown);
                shown.FontFamily = choice.Face;
            });
        });
        bool filling = false;
        Fill(null);
        box.SelectionChanged += (_, _) =>
        {
            if (!filling && box.SelectedItem is Choice choice)
            {
                chosen = choice.Name;
                change(s => set(s, choice.Name));
            }
        };
        IdeErrors.Observe(FillAsync());
        return box;

        async Task FillAsync() => Fill(await fonts.InstalledAsync());

        // Before the installed fonts are found, the list holds the first choice, the fonts' own and the one in force.
        void Fill(IReadOnlyList<string>? installed)
        {
            List<Choice> choices = [none is null ? new(null, Words.Verbatim(fonts.Carried), fonts.Face) : new(null, none, FontFamily.Default)];
            if (none is not null)
            {
                choices.Add(new(fonts.Carried, Words.Verbatim(fonts.Carried), fonts.Face));
            }
            choices.AddRange(fonts.Own().Select(own => new Choice(own.Name, own.Shown, own.Face)));
            choices.AddRange((installed ?? []).Select(name => new Choice(name, Words.Verbatim(name), new FontFamily(name))));
            int at = choices.FindIndex(c => string.Equals(c.Name, chosen, StringComparison.OrdinalIgnoreCase));
            if (at < 0 && none is null && string.Equals(chosen, fonts.Carried, StringComparison.OrdinalIgnoreCase))
            {
                at = 0;
            }
            if (at < 0 && chosen is not null)
            {
                Words shown = installed is null ? Words.Verbatim(chosen) : SettingsWords.FontUnusable(chosen, fonts.Unusable(chosen));
                choices.Insert(1, new(chosen, shown, fonts.Named(chosen) ?? FontFamily.Default));
                at = 1;
            }
            filling = true;
            box.ItemsSource = choices;
            box.SelectedIndex = Math.Max(0, at);
            filling = false;
        }
    }

    public override AppSettings Clamp(AppSettings settings) => set(settings, Trimmed(get(settings)));

    public override AppSettings Other(AppSettings settings) => set(settings, get(settings) is null ? fonts.Carried : null);

    public override string? Refused(AppSettings was, AppSettings now) =>
        Trimmed(get(now)) is { } name && !string.Equals(name, Trimmed(get(was)), StringComparison.OrdinalIgnoreCase) && RefusalOf(now) is { } why
            ? $"{Row!.Label.English} {name} ({SettingsDialog.PlaceOfPage(Row.Page)}) {why.English}"
            : null;

    public override Words? RefusalOf(AppSettings settings) => Trimmed(get(settings)) is { } name ? fonts.WhyNot(name) : null;

    private static string? Trimmed(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    /// <summary>A row of the list: the name it sets (null for the first), the words shown, and the face they are shown in.</summary>
    private sealed record Choice(string? Name, Words Shown, FontFamily Face)
    {
        public override string ToString() => Shown.Shown;
    }
}

/// <summary>What a font setting offers and takes: the font Passenger carries, by its name and face, any choices of its
/// own after it, the installed families it takes, and why it refuses a name.</summary>
public abstract class FontChoices
{
    /// <summary>Code's: the carried JetBrains Mono or an installed monospaced family (<see cref="CodeFonts"/>).</summary>
    public static readonly FontChoices Code = new CodeChoices();

    /// <summary>The window's: the carried Inter, the system's own UI font or any installed family (<see cref="WindowFonts"/>).</summary>
    public static readonly FontChoices Window = new WindowChoices();

    /// <summary>The carried font's name.</summary>
    public abstract string Carried { get; }

    /// <summary>The carried font.</summary>
    public abstract FontFamily Face { get; }

    /// <summary>The choices after the carried font and before the installed families: each the name it sets, the words
    /// shown and its face.</summary>
    public virtual IReadOnlyList<(string Name, Words Shown, FontFamily Face)> Own() => [];

    /// <summary>The installed families it takes, by name in order.</summary>
    public abstract Task<IReadOnlyList<string>> InstalledAsync();

    /// <summary>The family a name gives, or null for one it refuses.</summary>
    public abstract FontFamily? Named(string name);

    /// <summary>Why a name gives no font, as words after it; null where it gives one.</summary>
    public abstract Words? WhyNot(string name);

    /// <summary>A name it refuses, as the list says so after it: "not installed".</summary>
    public abstract Words Unusable(string name);

    private sealed class CodeChoices : FontChoices
    {
        public override string Carried => CodeFonts.Carried;

        public override FontFamily Face => CodeEditor.CodeFont;

        public override Task<IReadOnlyList<string>> InstalledAsync() => CodeFonts.InstalledAsync();

        public override FontFamily? Named(string name) => CodeFonts.Named(name);

        public override Words? WhyNot(string name) => CodeFonts.WhyNot(name);

        public override Words Unusable(string name) => !CodeFonts.IsInstalled(name) ? SettingsWords.FontNotInstalled
            : CodeFonts.IsReadable(name.Trim()) ? SettingsWords.FontNotMonospaced : SettingsWords.FontUnreadable;
    }

    private sealed class WindowChoices : FontChoices
    {
        public override string Carried => WindowFontNames.Carried;

        public override FontFamily Face => WindowFonts.Carried;

        public override IReadOnlyList<(string Name, Words Shown, FontFamily Face)> Own() =>
            [(WindowFontNames.SystemUi, WindowFonts.SystemShown(), WindowFonts.Named(WindowFontNames.SystemUi) ?? FontFamily.Default)];

        public override Task<IReadOnlyList<string>> InstalledAsync() => WindowFonts.InstalledAsync();

        public override FontFamily? Named(string name) => WindowFonts.Named(name);

        public override Words? WhyNot(string name) => WindowFonts.WhyNot(name);

        public override Words Unusable(string name) => WindowFonts.Choice(name) is { Kind: WindowFontKind.Installed } ? SettingsWords.FontUnreadable : SettingsWords.FontNotInstalled;
    }
}
