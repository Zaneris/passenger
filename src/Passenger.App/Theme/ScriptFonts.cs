using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Whether a Linux has a font for the script of a language Passenger carries, where fontconfig may list none (a
/// minimal install, WSL): Passenger carries Latin's letters alone, so a language written in another script (Hindi's
/// Devanagari, Punjabi's Gurmukhi, Chinese, Japanese) would draw as boxes without one. Such a language is never put in force:
/// Settings greys it and refuses it to an agent (<see cref="LanguageSetting"/>), <c>--language</c> refuses it, and one
/// kept gives way (<see cref="LanguageSetting.InForce"/>), each saying why and what adds a font (<see cref="Lacking"/>,
/// <see cref="LinuxFonts"/>).</summary>
public static class ScriptFonts
{
    /// <summary>What each carried language's check came to, by its tag: null where its script draws.</summary>
    private static readonly ConcurrentDictionary<string, LinuxFonts.Lack?> Checked = new(StringComparer.Ordinal);

    /// <summary>Why the language can't be read here and what adds a font for it, on Linux where no face draws its own name;
    /// null where one does, elsewhere, and before Avalonia's fonts are set up.</summary>
    public static Words? Lacking(UiLanguage language) => LackOf(language) is { } lack ? Why(NameShown(language), lack) : null;

    /// <summary>Why a language (named in the words in force) can't be read, no installed face drawing it, and what adds one.</summary>
    public static Words Why(Words language, LinuxFonts.Lack lack) => SettingsWords.LanguageNoFont(language, Install(lack));

    /// <summary>What a person who kept a language no installed face draws is told: why, the language put in force in its
    /// place, and what adds a font; null where it draws.</summary>
    public static Words? FellBack(UiLanguage kept, UiLanguage shown) =>
        LackOf(kept) is { } lack ? SettingsWords.LanguageFellBack(NameShown(kept), NameShown(shown), Install(lack)) : null;

    /// <summary>What adds a font for the language where no face draws its own name; null where one does.</summary>
    private static LinuxFonts.Lack? LackOf(UiLanguage language)
    {
        if (!OperatingSystem.IsLinux() || language.Reached is not { } culture || Avalonia.Application.Current is null)
        {
            return null;
        }
        return Checked.GetOrAdd(culture.Name, _ =>
        {
            if (Draws(LanguageSetting.NameOf(language).English, culture))
            {
                return null;
            }
            string? osRelease = File.Exists("/etc/os-release") ? File.ReadAllText("/etc/os-release")
                : File.Exists("/usr/lib/os-release") ? File.ReadAllText("/usr/lib/os-release") : null;
            return LinuxFonts.For(culture.Name, osRelease);
        });
    }

    /// <summary>A language's name in the words in force.</summary>
    private static Words NameShown(UiLanguage language) => SettingsWords.LanguageName(LanguageSetting.KeyOf(language));

    /// <summary>What adds a font: the command installing one, else the family to look for, else the distribution's packages.</summary>
    private static Words Install(LinuxFonts.Lack lack) =>
        lack.Command is { } command ? SettingsWords.FontInstallAsWith(command)
        : lack.Family is { } family ? SettingsWords.FontInstallSuchAs(family)
        : SettingsWords.FontInstallFromPackages;

    /// <summary>Whether every letter of a text draws: in the carried Inter, else in the face the font manager falls back to.</summary>
    private static bool Draws(string text, CultureInfo culture)
    {
        FontFamily window = WindowFonts.Carried;
        FontManager.Current.TryGetGlyphTypeface(new Typeface(window), out GlyphTypeface? inter);
        foreach (Rune letter in text.EnumerateRunes().Where(Rune.IsLetter))
        {
            // The platform in the language itself, which the font manager answers in the one in force alone.
            if (inter?.CharacterToGlyphMap.TryGetGlyph(letter.Value, out _) != true
                && PlatformFallback.Named(letter.Value, new FontCollectionKey(FontStyle.Normal, FontWeight.Normal, FontStretch.Normal), window.Name, culture.Name)
                    ?.CharacterToGlyphMap.TryGetGlyph(letter.Value, out _) != true
                && !(FontManager.Current.TryMatchCharacter(letter.Value, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, window, null, out Typeface face)
                    && face.GlyphTypeface.CharacterToGlyphMap.TryGetGlyph(letter.Value, out _)))
            {
                return false;
            }
        }
        return true;
    }
}
