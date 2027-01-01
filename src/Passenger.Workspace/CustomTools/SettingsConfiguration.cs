using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.Workspace.CustomTools;

/// <summary>A project's settings in its App.config (a web application's Web.config), where a person changes them once the program is
/// built: each class's in a section of its name, the application's apart from the user's, and its connection strings among the
/// configuration's own. Everything else of the file stays as it is written.</summary>
public static class SettingsConfiguration
{
    private const string ConnectionStrings = "connectionStrings";
    private const string Sections = "configSections";

    /// <summary>The configuration a project holds; null where it holds none, whose program reads the values in its code.</summary>
    public static string? FileOf(ProjectModel project)
    {
        string name = project.IsWebApplication ? "Web.config" : "App.config";
        return (project.Evaluated?.Items ?? []).FirstOrDefault(i => PathNames.Same(Path.GetDirectoryName(i.Path)!, project.Folder)
            && Path.GetFileName(i.Path).Equals(name, StringComparison.OrdinalIgnoreCase))?.Path;
    }

    /// <summary>A configuration's text with a class's settings as its file now has them: one added since the code was made last put in,
    /// one gone from it taken out, one that changed its scope moved, and a value that was the one the code stated moved with it. A
    /// value written into the configuration by hand stays. Null where nothing of it changes, or it reads as no configuration.</summary>
    /// <param name="formerly">The name the class had in the code made last, where it is another now: what the configuration says of it
    /// goes along.</param>
    public static string? With(string text, string type, SettingsFile settings, string? before, string? formerly)
    {
        XmlText xml;
        try
        {
            xml = new XmlText(text);
        }
        catch (XmlException)
        {
            return null;
        }
        if (xml.Root.Name.LocalName != "configuration")
        {
            return null;
        }
        IReadOnlyDictionary<string, string?> had = before is null ? new Dictionary<string, string?>() : SettingsCode.Stated(before);
        if (formerly is not null && formerly != type)
        {
            Rename(xml, formerly, type, had.Keys);
        }
        foreach (string gone in had.Keys.Where(name => !settings.Settings.Any(s => s.Name == name)))
        {
            Remove(xml, Connection(xml, type, gone));
            Remove(xml, Setting(xml, type, gone, user: false));
            Remove(xml, Setting(xml, type, gone, user: true));
        }
        foreach (SettingEntry setting in settings.Settings)
        {
            if (setting.Type == SettingEntry.ConnectionString)
            {
                Connect(xml, type, setting, had);
            }
            else
            {
                Set(xml, type, setting, had);
            }
        }
        return xml.Text == text ? null : xml.Text;
    }

    /// <summary>Names a class's sections and connection strings as it is now called, where nothing of that name is there yet.</summary>
    private static void Rename(XmlText xml, string from, string to, IEnumerable<string> settings)
    {
        foreach (bool user in (bool[])[true, false])
        {
            // One kept in a file of its own is named in that file too, which isn't read here: both stay as they are.
            if (Section(xml, to, user) is not null || Section(xml, from, user) is { } there && there.Attribute("configSource") is not null)
            {
                continue;
            }
            if (Named("section", from, Named("sectionGroup", Group(user), xml.Section(Sections))) is { } declared)
            {
                xml.SetAttribute(declared, "name", to);
            }
            if (Section(xml, from, user) is { } section)
            {
                string written = xml.OuterOf(section), named = $"<{to}{written[(1 + from.Length)..]}";
                int close = named.LastIndexOf($"</{from}", StringComparison.Ordinal);
                xml.Replace(section, close < 0 ? named : $"{named[..(close + 2)]}{to}>");
            }
        }
        foreach (string setting in settings)
        {
            if (Connection(xml, from, setting) is { } connection && Connection(xml, to, setting) is null)
            {
                xml.SetAttribute(connection, "name", $"{to}.{setting}");
            }
        }
    }

    private static void Connect(XmlText xml, string type, SettingEntry setting, IReadOnlyDictionary<string, string?> had)
    {
        if (Connection(xml, type, setting.Name) is { } written)
        {
            if (written.Attribute("connectionString")?.Value is { } now && Follows(now, setting, had))
            {
                xml.SetAttribute(written, "connectionString", setting.Value ?? string.Empty);
            }
            return;
        }
        if (had.ContainsKey(setting.Name) || xml.Section(ConnectionStrings)?.Attribute("configSource") is not null)
        {
            return;
        }
        if (xml.Section(ConnectionStrings) is null)
        {
            xml.Append(xml.Root, $"<{ConnectionStrings} />", ownLine: true);
        }
        string provider = setting.ConnectionProvider is { } named ? $"{xml.NewLine}{xml.IndentIn(xml.Section(ConnectionStrings)!)}{xml.Unit}providerName=\"{XmlEntities.Encode(named, '"')}\"" : string.Empty;
        xml.Append(xml.Section(ConnectionStrings)!, $"<add name=\"{type}.{setting.Name}\" connectionString=\"{XmlEntities.Encode(setting.Value ?? string.Empty, '"')}\"{provider} />", ownLine: true);
    }

    private static void Set(XmlText xml, string type, SettingEntry setting, IReadOnlyDictionary<string, string?> had)
    {
        bool isText = setting.Type is SettingEntry.WebServiceUrl or "System.String";
        string? kept = null;
        if (Setting(xml, type, setting.Name, !setting.IsUser) is { } elsewhere)
        {
            // Its scope changed: what the configuration says of it goes along.
            kept = Follows(ValueIn(elsewhere), setting, had) ? null : ValueIn(elsewhere);
            Remove(xml, elsewhere);
        }
        else if (Setting(xml, type, setting.Name, setting.IsUser) is { } written)
        {
            if (Follows(ValueIn(written), setting, had) && (isText || setting.Value is { Length: > 0 }))
            {
                xml.Replace(written, Written(xml, Section(xml, type, setting.IsUser)!, setting, setting.Value));
            }
            return;
        }
        else if (had.ContainsKey(setting.Name))
        {
            return;
        }
        string? value = kept ?? setting.Value;
        if (!isText && value is not { Length: > 0 })
        {
            return;
        }
        if (Declare(xml, type, setting.IsUser) is { } section)
        {
            xml.Append(section, Written(xml, section, setting, value), ownLine: true);
        }
    }

    /// <summary>Whether a value in the configuration is the one the code stated, so it moves with the file's; one of another text was
    /// written there by a person.</summary>
    private static bool Follows(string now, SettingEntry setting, IReadOnlyDictionary<string, string?> had) =>
        Even(now) != Even(setting.Value) && had.TryGetValue(setting.Name, out string? stated) && Even(now) == Even(stated);

    private static string Even(string? value) => value is null ? string.Empty
        : AsXml(value) is { } document ? document.ToString(SaveOptions.DisableFormatting) : value.ReplaceLineEndings("\n");

    /// <summary>A value .NET keeps as XML (a list of texts), its document's element; null for one kept as its text.</summary>
    private static XElement? AsXml(string value)
    {
        if (!value.TrimStart().StartsWith("<?xml", StringComparison.Ordinal))
        {
            return null;
        }
        try
        {
            return XDocument.Parse(value.TrimStart()).Root;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static string ValueIn(XElement setting)
    {
        XElement? value = setting.Element("value");
        return value?.Elements().FirstOrDefault() is { } nested ? "<?xml version=\"1.0\"?>" + nested.ToString(SaveOptions.DisableFormatting) : value?.Value ?? string.Empty;
    }

    private static string Written(XmlText xml, XElement section, SettingEntry setting, string? value)
    {
        string indent = xml.IndentIn(section);
        XElement? nested = value is null ? null : AsXml(value);
        string within = nested is not null ? $"<value>{xml.NewLine}{indent}{xml.Unit}{xml.Unit}{nested.ToString().ReplaceLineEndings(xml.NewLine + indent + xml.Unit + xml.Unit)}{xml.NewLine}{indent}{xml.Unit}</value>"
            : value is { Length: > 0 } ? $"<value>{XmlEntities.Encode(value.ReplaceLineEndings(xml.NewLine))}</value>" : "<value />";
        return $"<setting name=\"{setting.Name}\" serializeAs=\"{(nested is null ? "String" : "Xml")}\">{xml.NewLine}{indent}{xml.Unit}{within}{xml.NewLine}{indent}</setting>";
    }

    private static string Group(bool user) => user ? "userSettings" : "applicationSettings";

    private static XElement? Section(XmlText xml, string type, bool user) => xml.Section(Group(user))?.Element(type);

    private static XElement? Setting(XmlText xml, string type, string name, bool user) => Section(xml, type, user)?.Elements("setting").FirstOrDefault(s => s.Attribute("name")?.Value == name);

    private static XElement? Connection(XmlText xml, string type, string name) =>
        xml.Section(ConnectionStrings)?.Elements("add").FirstOrDefault(a => a.Attribute("name")?.Value == $"{type}.{name}");

    private static void Remove(XmlText xml, XElement? element)
    {
        if (element is not null)
        {
            xml.Remove(element);
        }
    }

    /// <summary>A class's section of the user's or the application's settings, declared as .NET's configuration asks where it isn't
    /// yet; null where the configuration keeps it in a file of its own.</summary>
    private static XElement? Declare(XmlText xml, string type, bool user)
    {
        const string Of = "System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";
        string group = Group(user);
        if (Section(xml, type, user) is { } there)
        {
            return there.Attribute("configSource") is null ? there : null;
        }
        if (xml.Section(Sections) is null)
        {
            // .NET reads it only as the configuration's first element.
            if (xml.Root.Elements().FirstOrDefault() is { } first)
            {
                xml.Before(first, $"<{Sections} />");
            }
            else
            {
                xml.Append(xml.Root, $"<{Sections} />", ownLine: true);
            }
        }
        if (Named("sectionGroup", group, xml.Section(Sections)) is null)
        {
            xml.Append(xml.Section(Sections)!, $"<sectionGroup name=\"{group}\" type=\"System.Configuration.{(user ? "User" : "Application")}SettingsGroup, {Of}\" />", ownLine: true);
        }
        if (Named("section", type, Named("sectionGroup", group, xml.Section(Sections))) is null)
        {
            xml.Append(Named("sectionGroup", group, xml.Section(Sections))!,
                $"<section name=\"{type}\" type=\"System.Configuration.ClientSettingsSection, {Of}\"{(user ? " allowExeDefinition=\"MachineToLocalUser\"" : string.Empty)} requirePermission=\"false\" />", ownLine: true);
        }
        if (xml.Section(group) is null)
        {
            xml.Append(xml.Root, $"<{group} />", ownLine: true);
        }
        xml.Append(xml.Section(group)!, $"<{type} />", ownLine: true);
        return Section(xml, type, user);
    }

    private static XElement? Named(string element, string name, XElement? within) => within?.Elements(element).FirstOrDefault(e => e.Attribute("name")?.Value == name);
}
