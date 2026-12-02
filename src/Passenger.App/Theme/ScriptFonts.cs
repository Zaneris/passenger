using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Avalonia.Media;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Whether a Linux has a font for the script of the language Passenger's words are read in, where fontconfig may
/// list none (a minimal install, WSL): Passenger carries the faces of Latin's, Devanagari's and Gurmukhi's letters, but none
/// for Chinese, whose words would draw as boxes. Where no face draws the language's own name, why and what adds one is said
/// in English, which the carried faces draw (<see cref="Lacking"/>, <see cref="LinuxFonts"/>): on standard error and in the
/// log once for each language, and in each window's banner while it is in force.</summary>
public static class ScriptFonts
{
    /// <summary>What each language's check came to, by its tag: null where its script draws.</summary>
    private static readonly ConcurrentDictionary<string, LinuxFonts.Lack?> Checked = new(StringComparer.Ordinal);

    /// <summary>Why the language's words draw as boxes and what adds a font for them, on Linux where no face draws its own
    /// name; null where one does, or elsewhere. Said once for each language on standard error and in the log.</summary>
    public static LinuxFonts.Lack? Lacking(UiLanguage language)
    {
        if (!OperatingSystem.IsLinux() || language.Reached is not { } culture || Avalonia.Application.Current is null)
        {
            return null;
        }
        return Checked.GetOrAdd(language.Tag, _ =>
        {
            if (Draws(LanguageSetting.NameOf(language).English, culture))
            {
                return null;
            }
            string? osRelease = File.Exists("/etc/os-release") ? File.ReadAllText("/etc/os-release")
                : File.Exists("/usr/lib/os-release") ? File.ReadAllText("/usr/lib/os-release") : null;
            LinuxFonts.Lack lack = LinuxFonts.For(culture.Name, SettingsWords.LanguageName(LanguageSetting.KeyOf(language)).English, osRelease);
            IdeErrors.Write($"Fonts: {lack.Said}");
            Console.Error.WriteLine($"passenger: {lack.Said}");
            return lack;
        });
    }

    /// <summary>Whether every letter of a text draws: in the carried Inter, else in the face the font manager falls back to,
    /// the platform's or one Passenger carries for a script.</summary>
    private static bool Draws(string text, CultureInfo culture)
    {
        FontFamily window = WindowFonts.Carried;
        FontManager.Current.TryGetGlyphTypeface(new Typeface(window), out GlyphTypeface? inter);
        foreach (Rune letter in text.EnumerateRunes().Where(Rune.IsLetter))
        {
            if (inter?.CharacterToGlyphMap.TryGetGlyph(letter.Value, out _) != true
                && !(FontManager.Current.TryMatchCharacter(letter.Value, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, window, culture, out Typeface face)
                    && face.GlyphTypeface.CharacterToGlyphMap.TryGetGlyph(letter.Value, out _)))
            {
                return false;
            }
        }
        return true;
    }
}
