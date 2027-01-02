using System.Xml;
using System.Xml.Linq;

namespace Passenger.Workspace;

/// <summary>The .NET Framework an app.config's startup asks Windows to start its program on.</summary>
public static class StartupRuntime
{
    /// <summary>An app.config's text with its one supported runtime naming a .NET Framework 4 version, the rest as written; null
    /// where it names none, or several, which are the person's own choice, and for a version before 4, which runs on the runtime of 2.0
    /// as every one before it.</summary>
    public static string? Written(string text, string framework)
    {
        if (Version.Parse(framework).Major < 4)
        {
            return null;
        }
        try
        {
            XmlText xml = new(text);
            if (xml.Root.Elements().Where(e => e.Name.LocalName == "startup").SelectMany(s => s.Elements()).Where(e => e.Name.LocalName == "supportedRuntime").ToList() is not [XElement])
            {
                return null;
            }
            xml.SetAttribute(Runtime(xml), "version", "v4.0");
            xml.SetAttribute(Runtime(xml), "sku", $".NETFramework,Version=v{framework}");
            return xml.Text;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static XElement Runtime(XmlText xml) => xml.Root.Elements().Where(e => e.Name.LocalName == "startup").SelectMany(s => s.Elements()).First(e => e.Name.LocalName == "supportedRuntime");
}
