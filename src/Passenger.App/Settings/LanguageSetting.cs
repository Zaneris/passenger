using System.Globalization;
using Avalonia.Controls;
using Passenger.Core;

namespace Passenger.App.Settings;

/// <summary>The language a person reads Passenger in: the system's (null: its preferred languages followed to the first
/// Passenger carries, else English), English ("en"), or a language Passenger carries by its tag, each choice named in itself
/// and in the language in force. A tag this build does not carry follows the system again.</summary>
public sealed class LanguageSetting(Func<AppSettings, string?> get, Func<AppSettings, string?, AppSettings> set, SettingRow row) : Setting(row)
{
    /// <summary>The tag English is kept as.</summary>
    public const string English = "en";

    /// <summary>The languages Passenger carries beside English, as its build found their translations.</summary>
    public static IReadOnlyList<CultureInfo> Carried { get; } = UiLanguage.CarriedBy(typeof(LanguageSetting).Assembly);

    /// <summary>The values a person may choose, in Settings' order: the system's, English, then each carried language.</summary>
    public static IReadOnlyList<string?> Values { get; } = [null, English, .. Carried.Select(c => c.Name)];

    /// <summary>The language a value puts in force, the system's languages read now for null.</summary>
    public static UiLanguage InForce(string? value) =>
        value is null ? UiLanguage.Choose(SystemLanguages.Read(), Carried) : UiLanguage.Of(value, Carried) ?? UiLanguage.English;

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

    /// <summary>A choice of language as Settings lists it: its name in itself, then in the language in force where that
    /// names it otherwise ("Deutsch — German"), so a person who reads neither can find their own.</summary>
    public static Words ListedAs(UiLanguage language)
    {
        Words own = NameOf(language);
        Words shown = SettingsWords.LanguageName(KeyOf(language));
        return shown.Shown is { Length: > 0 } yours && yours != own.Shown ? SettingsWords.LanguageNamedInBoth(own, shown) : own;
    }

    /// <summary>A language's case of <see cref="SettingsWords.LanguageName"/>: its tag, a script's after an underscore.</summary>
    internal static string KeyOf(UiLanguage language) => (language.Reached?.Name ?? English).Replace('-', '_');

    public override Control Editor(AppSettings now, Action<Func<AppSettings, AppSettings>> change)
    {
        Words[] names = [SettingsWords.LanguageSystem(NameOf(InForce(null))), .. Values.Skip(1).Select(v => ListedAs(InForce(v)))];
        FormDropDown box = new()
        {
            ItemsSource = names.Select(n => n.Shown).ToArray(),
            SelectedIndex = Math.Max(0, Values.ToList().IndexOf(get(now))),
        };
        box.SelectionChanged += (_, _) => change(s => set(s, Values[Math.Max(0, box.SelectedIndex)]));
        return box;
    }

    public override AppSettings Clamp(AppSettings settings) => Values.Contains(get(settings)) ? settings : set(settings, null);

    public override AppSettings Other(AppSettings settings) => set(settings, get(settings) is null ? English : null);
}
