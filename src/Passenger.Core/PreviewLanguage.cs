using System.Globalization;

namespace Passenger.Core;

/// <summary>The language a page is drawn in, as the previewed app's own code and resources read it: the culture of the thread
/// that draws, and of those started from then on. Linked into each previewer and the inspector in Avalonia's.</summary>
public static class PreviewLanguage
{
    /// <summary>The cultures the app started in, for a page asked in none.</summary>
    private static readonly (CultureInfo Culture, CultureInfo Ui) Own = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);

    /// <summary>Draws in a language from now, by its culture's name; null for the app's own.</summary>
    public static void Speak(string? language)
    {
        (CultureInfo culture, CultureInfo ui) = language is null ? Own : (CultureInfo.GetCultureInfo(language), CultureInfo.GetCultureInfo(language));
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = ui;
    }
}
