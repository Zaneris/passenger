using System.Globalization;
using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>The language a person reads Passenger in: the system's (null: its preferred languages followed to the first
/// Passenger carries, else English), English ("en"), or a language Passenger carries by its tag, each choice listed by its
/// name in itself and heard by a screen reader in the language in force too. A tag this build does not carry follows the
/// system again. A language no installed face draws (<see cref="ScriptFonts.Lacking"/>) is greyed, saying why, refused to
/// an agent, passed over among the system's, and, kept from before, never put in force: the system's is in its place, else
/// English.</summary>
public sealed class LanguageSetting(Func<AppSettings, string?> get, Func<AppSettings, string?, AppSettings> set, SettingRow row) : Setting(row)
{
    /// <summary>The tag English is kept as.</summary>
    public const string English = "en";

    /// <summary>The languages Passenger carries beside English, as its build found their translations.</summary>
    public static IReadOnlyList<CultureInfo> Carried { get; } = UiLanguage.CarriedBy(typeof(LanguageSetting).Assembly);

    /// <summary>The values a person may choose, in Settings' order: the system's, English, then each carried language.</summary>
    public static IReadOnlyList<string?> Values { get; } = [null, English, .. Carried.Select(c => c.Name)];

    /// <summary>The language a value puts in force, the system's languages read now for null: one no installed face draws
    /// never, the system's in its place, else English.</summary>
    public static UiLanguage InForce(string? value) =>
        value is not null && Named(value) is var named && ScriptFonts.Lacking(named) is null ? named
            : UiLanguage.Choose(SystemLanguages.Read().Where(tag => UiLanguage.Of(tag, Carried) is not { } language || ScriptFonts.Lacking(language) is null), Carried);

    /// <summary>The language a value other than the system's names, whether a face draws it or not.</summary>
    private static UiLanguage Named(string value) => UiLanguage.Of(value, Carried) ?? UiLanguage.English;

    /// <summary>Why a value can't be chosen, its language drawn by no installed face; null where it can, the system's always.</summary>
    public static Words? WhyNot(string? value) => value is null ? null : ScriptFonts.Lacking(Named(value));

    /// <summary>What a person who kept a value no installed face draws is told, naming the language in force in its place;
    /// null where it draws.</summary>
    public static Words? FellBack(string value) => ScriptFonts.FellBack(Named(value), InForce(value));

    /// <summary>The language the settings kept in the state folder choose, read now on any thread, before any window takes
    /// them (as a start hands it to what reads it once, the system's panels and file types); null where they follow the
    /// system's languages, or keep none.</summary>
    public static UiLanguage? Kept() =>
        new State.StateDocument<AppSettings>(Path.Combine(State.StateStore.DefaultRoot, State.StateStore.SettingsFile)).KeptNow()?.DisplayLanguage is { } value
            ? InForce(value) : null;

    /// <summary>A language's name in itself ("Deutsch", "Português (Brasil)", "English"), as its own words name it, or as its
    /// culture does where they name it none.</summary>
    public static Words NameOf(UiLanguage language)
    {
        Words name = SettingsWords.LanguageName(KeyOf(language));
        string own = name.In(language);
        return Words.Verbatim(language.Reached is { } reached && (own.Length == 0 || own == name.English)
            ? reached.TextInfo.ToTitleCase(reached.NativeName) : own);
    }

    /// <summary>A choice of language as Settings lists it: its name in itself ("Deutsch"), as a person looking for their own
    /// reads it; in the language in force where no installed face draws its own name (<see cref="ScriptFonts.Lacking"/>),
    /// which would draw as boxes.</summary>
    public static Words ListedAs(UiLanguage language) =>
        ScriptFonts.Lacking(language) is not null && SettingsWords.LanguageName(KeyOf(language)) is { English.Length: > 0 } yours ? yours : NameOf(language);

    /// <summary>A choice of language as a screen reader names it and a search of the list finds it: its name in itself, then
    /// in the language in force where that names it otherwise ("Deutsch — German"), so a person who reads neither hears and
    /// finds their own.</summary>
    public static Words HeardAs(UiLanguage language)
    {
        Words own = NameOf(language);
        Words yours = SettingsWords.LanguageName(KeyOf(language));
        return Words.Unrepeated(SettingsWords.LanguageNamedInBoth(own, yours), own, yours);
    }

    /// <summary>A language's case of <see cref="SettingsWords.LanguageName"/>: its tag, a script's after an underscore.</summary>
    internal static string KeyOf(UiLanguage language) => (language.Reached?.Name ?? English).Replace('-', '_');

    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        ComboBoxItem[] items = DropDown.Choices(Values.Select(value => value is null ? SettingsWords.LanguageSystem(NameOf(InForce(null))) : ListedAs(Named(value))));
        foreach ((ComboBoxItem item, string? value) in items.Zip(Values))
        {
            ToolButtons.Grey(item, WhyNot(value));
            if (value is not null)
            {
                item[ShownWords.NameProperty] = HeardAs(Named(value));
            }
        }
        FormDropDown box = new() { Name = "LanguageChoice", ItemsSource = items, SelectedIndex = Math.Max(0, Values.ToList().IndexOf(get(now))) };
        box.SelectionChanged += (_, _) => change(s => set(s, Values[Math.Max(0, box.SelectedIndex)]));
        return box;
    }

    public override AppSettings Clamp(AppSettings settings) => Values.Contains(get(settings)) ? settings : set(settings, null);

    public override string? Refused(AppSettings was, AppSettings now) =>
        get(now) is not { } value || value == get(was) ? null
        : !Values.Contains(value) ? $"{Row!.Label.English} ({SettingsDialog.PlaceOfPage(Row.Page)}) has no language {value}: its languages are {Plural.Listed([.. Values.OfType<string>()])}, null following the system's"
        : WhyNot(value) is { } why ? $"{Row!.Label.English} {value} ({SettingsDialog.PlaceOfPage(Row.Page)}): {why.English}" : null;

    public override AppSettings Other(AppSettings settings) => set(settings, get(settings) is null ? English : null);
}
