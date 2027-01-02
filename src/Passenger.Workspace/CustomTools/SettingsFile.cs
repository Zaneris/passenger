using System.CodeDom.Compiler;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Workspace.CustomTools;

/// <summary>A setting of a .settings file: its .NET type as written there, whether it is the user's own (else the application's)
/// and roams with them, what the file says of it, the provider that keeps it, its value, and whether the code states that value as
/// its default.</summary>
public sealed record SettingEntry(string Name, string Type, bool IsUser, bool Roams, string? Description, string? Provider, string? Value, bool StatesDefault)
{
    /// <summary>The types that are none of .NET's: a connection string, kept in the configuration's own section of them, and a web
    /// service's address. Each is a string to the code.</summary>
    public const string ConnectionString = "(Connection string)";
    public const string WebServiceUrl = "(Web Service URL)";

    /// <summary>The ADO.NET provider a connection string names; null for none, and for any other setting.</summary>
    public string? ConnectionProvider { get; init; }
}

/// <summary>A project's settings as a .settings file holds them, in their order there; and whether Visual Basic's own settings are
/// to be named MySettings.</summary>
public sealed record SettingsFile(IReadOnlyList<SettingEntry> Settings, bool UsesMySettings)
{
    private static readonly XNamespace Schema = "http://schemas.microsoft.com/VisualStudio/2004/01/settings";
    private const string DefaultProfile = "(Default)";

    /// <summary>A .settings file's text read. Throws a
    /// <see cref="CustomToolFailure"/> naming the line for one that is no XML or holds a setting no code can have.</summary>
    public static SettingsFile Read(string text)
    {
        XElement root;
        try
        {
            using XmlTextReader reader = new(new StringReader(text)) { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            root = XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace).Root!;
        }
        catch (XmlException broken)
        {
            throw new CustomToolFailure(CustomToolWords.NotXml, broken.LineNumber, broken.LinePosition);
        }
        XNamespace space = root.Name.Namespace;
        if (root.Name.LocalName != "SettingsFile" || space != Schema && space != "uri:settings")
        {
            throw CustomToolFailure.At(root, CustomToolWords.NotSettings);
        }
        List<SettingEntry> settings = [];
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement each in root.Elements(space + "Settings").Elements(space + "Setting"))
        {
            if (Said(each, "Name") is not { } name || Said(each, "Type") is not { } type || Said(each, "Scope") is not { } scope)
            {
                throw CustomToolFailure.At(each, CustomToolWords.SettingLacks);
            }
            if (!CodeGenerator.IsValidLanguageIndependentIdentifier(name))
            {
                throw CustomToolFailure.At(each, CustomToolWords.NoSettingName(Words.Code(name)));
            }
            if (!names.Add(name))
            {
                throw CustomToolFailure.At(each, CustomToolWords.SettingTwice(Words.Code(name)));
            }
            settings.Add(new SettingEntry(name, type, scope != "Application", Yes(each, "Roaming") ?? false, Said(each, "Description"), Said(each, "Provider"),
                In(each, "Value"), Yes(each, "GenerateDefaultValueInCode") ?? true)
            {
                ConnectionProvider = type == SettingEntry.ConnectionString ? ProviderOf(In(each, "DesignTimeValue")) : null,
            });
        }
        return new SettingsFile(settings, Yes(root, "UseMySettingsClassName") ?? false);

        string? In(XElement setting, string named) =>
            setting.Elements(space + named).FirstOrDefault(v => v.Attribute("Profile")?.Value == DefaultProfile)?.Value;
    }

    private static string? Said(XElement element, string name) => element.Attribute(name)?.Value is { Length: > 0 } said ? said : null;

    private static bool? Yes(XElement element, string name) => Said(element, name)?.Trim() switch
    {
        null => null,
        "true" or "1" => true,
        "false" or "0" => false,
        { } other => throw CustomToolFailure.At(element, CustomToolWords.NeitherTrueNorFalse(name, Words.Code(other))),
    };

    /// <summary>The provider a connection string's design-time value names: an XML document of its own inside the file.</summary>
    private static string? ProviderOf(string? written)
    {
        try
        {
            return written is { Length: > 0 } && XDocument.Parse(written).Root?.Element("ProviderName")?.Value is { Length: > 0 } provider ? provider : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }
}
