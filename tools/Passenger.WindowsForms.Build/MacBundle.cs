using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.WindowsForms.Build;

/// <summary>What a Mac wants of an app beside its files: Info.plist, which says its name, version and icon, and the icon.</summary>
internal static class MacBundle
{
    private const string IconName = "app.icns";

    /// <summary>Writes the two into a folder.</summary>
    /// <param name="host">The program .NET starts an app by, whose oldest macOS is the app's.</param>
    /// <param name="languages">Those the app's own words are in, beside the one they are written in.</param>
    public static void Write(string into, AppFacts app, string identifier, IconPictures? icon, string host, IReadOnlyList<string> languages)
    {
        using FileStream program = File.OpenRead(host);
        List<(string Key, object Value)> says =
        [
            ("CFBundleName", app.Name),
            ("CFBundleDisplayName", app.Name),
            ("CFBundleIdentifier", identifier),
            ("CFBundleExecutable", app.Program),
            ("CFBundlePackageType", "APPL"),
            ("CFBundleInfoDictionaryVersion", "6.0"),
            ("CFBundleShortVersionString", app.Version),
            ("CFBundleVersion", app.Version),
            ("CFBundleDevelopmentRegion", "en"),
            // Its dates, numbers and the system's own panels in the person's language, whichever the app has words in, as on Windows.
            ("CFBundleAllowMixedLocalizations", true),
            ("NSHighResolutionCapable", true),
            // A WebBrowser shows a page without https, as Windows' does.
            ("NSAppTransportSecurity", new XElement("dict", new XElement("key", "NSAllowsArbitraryLoadsInWebContent"), new XElement("true"))),
        ];
        if (languages.Count > 0)
        {
            says.Add(("CFBundleLocalizations", new XElement("array", languages.Prepend("en").Distinct(StringComparer.OrdinalIgnoreCase).Select(each => new XElement("string", each)))));
        }
        if (MachOFile.OldestSystem(program) is { } oldest)
        {
            says.Add(("LSMinimumSystemVersion", oldest));
        }
        if (app.Copyright.Length > 0)
        {
            says.Add(("NSHumanReadableCopyright", app.Copyright));
        }
        if (icon is not null)
        {
            says.Add(("CFBundleIconFile", IconName));
            File.WriteAllBytes(Path.Combine(into, IconName), icon.Icns());
        }
        XElement written = new("dict", says.SelectMany(each => new[] { new XElement("key", each.Key), each.Value switch { bool yes => new XElement(yes ? "true" : "false"), XElement made => made, _ => new XElement("string", each.Value) } }));
        XDocument plist = new(new XDeclaration("1.0", "UTF-8", null), new XDocumentType("plist", "-//Apple//DTD PLIST 1.0//EN", "http://www.apple.com/DTDs/PropertyList-1.0.dtd", null), new XElement("plist", new XAttribute("version", "1.0"), written));
        File.WriteAllText(Path.Combine(into, "Info.plist"), $"{plist.Declaration}\n{plist}\n");
    }
}
