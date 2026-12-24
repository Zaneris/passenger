using System.Globalization;
using System.Resources;
using Passenger.Core;

namespace Passenger.Win32;

/// <summary>What a message box's buttons say, and its title where a program gives none (BoxWords.resx, by their keys), in the language
/// of the person's system, whatever the program speaks: on Windows they are the system's own words. English where none of the
/// languages the person asks for is here, as in an app that takes only some along.</summary>
internal static class BoxWords
{
    public const string Ok = nameof(Ok), Cancel = nameof(Cancel), Abort = nameof(Abort), Retry = nameof(Retry), Ignore = nameof(Ignore), Yes = nameof(Yes), No = nameof(No), TryAgain = nameof(TryAgain),
        Continue = nameof(Continue), Help = nameof(Help), Error = nameof(Error);

    private static readonly ResourceManager Held = new("Passenger.Win32.Controls.BoxWords", typeof(BoxWords).Assembly);
    private static readonly Lazy<CultureInfo> Language = new(() => Of(SystemLanguages.Read()));

    public static string Of(string key) => Of(key, Language.Value);

    internal static string Of(string key, CultureInfo language) => Held.GetString(key, language) ?? key;

    /// <summary>The first of the languages asked for that there are words of, or English, whose words are the assembly's own.</summary>
    internal static CultureInfo Of(IEnumerable<string> tags)
    {
        foreach (string tag in tags)
        {
            try
            {
                for (CultureInfo culture = CultureInfo.GetCultureInfo(tag); culture.Name.Length > 0; culture = culture.Parent)
                {
                    if (culture.Name == "en" || Held.GetResourceSet(culture, createIfNotExists: true, tryParents: false) is not null)
                    {
                        return culture;
                    }
                }
            }
            catch (CultureNotFoundException)
            {
                // An app that takes no cultures along knows none by name: the next, and English at last.
            }
        }
        return CultureInfo.InvariantCulture;
    }
}
