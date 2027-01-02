using System.Globalization;
using System.Resources;

namespace Passenger.WindowsForms.Build;

/// <summary>What a start of an app says to its person before any of the app runs (StartWords.resx, by their keys), in every language there are words of: a script has them all in it, as
/// nobody knows whose machine it will be.</summary>
internal static class StartWords
{
    public const string NeedsNet = nameof(NeedsNet);

    private static readonly ResourceManager Held = new("Passenger.WindowsForms.Build.StartWords", typeof(StartWords).Assembly);

    /// <summary>The languages beside this assembly, English first.</summary>
    private static IEnumerable<CultureInfo> Languages => Directory.EnumerateFiles(AppContext.BaseDirectory, "Passenger.WindowsForms.Build.resources.dll", SearchOption.AllDirectories)
        .Select(each => CultureInfo.GetCultureInfo(Path.GetFileName(Path.GetDirectoryName(each))!)).OrderBy(each => each.Name, StringComparer.Ordinal).Prepend(CultureInfo.InvariantCulture);

    /// <summary>The branches of a shell's case over a locale's name (de_CH.UTF-8), each with what it runs; English's, which takes any other, is the last.</summary>
    /// <param name="said">The words as the shell is to have them.</param>
    public static string Branches(string key, Func<string, string> said) => string.Join('\n', Languages.Reverse().Select(each => $"{Locales(each)}) {said(Held.GetString(key, each)!)} ;;"));

    /// <summary>A language's locales. Chinese has its script by the country there: simplified in China and Singapore.</summary>
    private static string Locales(CultureInfo language) => language.Name switch { "" => "*", "zh-Hans" => "zh | zh_CN* | zh_SG* | zh_Hans*", var name => $"{name} | {name}[_.@]*" };
}
