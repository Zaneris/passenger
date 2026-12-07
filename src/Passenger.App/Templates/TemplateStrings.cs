using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.App.Templates;

/// <summary>Which of a template's own translations of its words (its localize/templatestrings.CULTURE.json files) New
/// Project reads in the language in force.</summary>
public static class TemplateStrings
{
    /// <summary>A template's words where it carries none in the language read.</summary>
    public static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

    /// <summary>The culture of those a template carries its words in that is nearest a language: the asked culture's own or
    /// a parent's (fr-CA, then fr), else a region's of the language reached (pt-BR for pt); null for none, and for English.</summary>
    public static string? Nearest(IReadOnlyCollection<string> carried, UiLanguage language)
    {
        if (language.Reached is not { } reached)
        {
            return null;
        }
        foreach (CultureInfo step in UiLanguage.Chain(language.Asked))
        {
            if (carried.FirstOrDefault(c => string.Equals(c, step.Name, StringComparison.OrdinalIgnoreCase)) is { } own)
            {
                return own;
            }
        }
        return carried.Order(StringComparer.Ordinal).FirstOrDefault(c => UiLanguage.Known(c) is { } culture
            && UiLanguage.Chain(culture).Any(step => string.Equals(step.Name, reached.Name, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>A label without its access-key underscores ("Do not use _top-level statements"), and without the key a
    /// translation names apart after its words ("最上位レベルのステートメントを使用しない(_T)").</summary>
    public static string Plain(string text) => Regex.Replace(Regex.Replace(text, @"\s*[(（]_[\p{L}\p{Nd}][)）]$", string.Empty), "_(_?)", "$1");
}
