using System.Collections.Concurrent;
using System.Globalization;

namespace Passenger.Core;

/// <summary>A culture's language as a person reads it, one way wherever it is said: in the reader's language as .NET's
/// globalization data names it there ("Französisch", "français (Canada)"), in English for an agent and a log ("French",
/// "French (Canada)"), and as its tag where .NET has no data for it.</summary>
public static class CultureNames
{
    private static readonly ConcurrentDictionary<(string Culture, string Reader), string> Named = new();

    /// <summary>The culture's language as Words, for a message's argument.</summary>
    public static Words Words(string culture) => Core.Words.Of(new SaidLanguage(culture));

    /// <summary>The culture's language named in <paramref name="reader"/>'s, in English for the invariant culture.</summary>
    private static string In(string culture, CultureInfo reader) => Named.GetOrAdd((culture, reader.Name), key => Name(key.Culture, reader));

    private static string Name(string culture, CultureInfo reader)
    {
        CultureInfo named;
        try
        {
            named = CultureInfo.GetCultureInfo(culture);
        }
        catch (CultureNotFoundException)
        {
            return culture;
        }
        if (named.EnglishName is not { Length: > 0 } english || english.StartsWith("Unknown", StringComparison.Ordinal))
        {
            return culture;
        }
        if (reader.Name.Length == 0 || ExecutionContext.Capture() is not { } context)
        {
            return english;
        }
        string said = english;
        // DisplayName names a culture in the thread's UI culture, set here only within a context Run puts back as it ends.
        ExecutionContext.Run(context, _ =>
        {
            CultureInfo.CurrentUICulture = reader;
            said = named.DisplayName;
        }, null);
        return said.Length > 0 ? said : english;
    }

    private sealed record SaidLanguage(string Culture) : ISaid
    {
        public KeptSaid Keep() => new("language", Items: [new KeptWords(Culture)]);

        public string In(UiLanguage language) => CultureNames.In(Culture, language.Formats);
    }
}
