using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>The versions .NET Framework is to take a program's libraries at where others were built against older ones, which it
/// otherwise refuses to load: the binding redirects of an app.config or a web.config, as NuGet writes them in Visual Studio.</summary>
public static class AssemblyRedirects
{
    private static readonly XNamespace Binding = "urn:schemas-microsoft-com:asm.v1";

    /// <summary>The libraries of these files another of them names at another version, each with a strong name, by which alone .NET
    /// Framework compares versions; a file that is no library of .NET's is passed over.</summary>
    public static IReadOnlyList<AssemblyName> Needed(IEnumerable<string> files)
    {
        Dictionary<string, AssemblyName> here = new(StringComparer.OrdinalIgnoreCase);
        List<AssemblyName> named = [];
        foreach (string file in files)
        {
            try
            {
                using PEReader image = new(File.OpenRead(file));
                if (!image.HasMetadata)
                {
                    continue;
                }
                MetadataReader reader = image.GetMetadataReader();
                AssemblyName own = reader.GetAssemblyDefinition().GetAssemblyName();
                here.TryAdd(own.Name!, own);
                named.AddRange(reader.AssemblyReferences.Select(r => reader.GetAssemblyReference(r).GetAssemblyName()));
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException)
            {
                // The build says what is wrong with a library it can't read.
            }
        }
        return [.. here.Values.Where(library => library.GetPublicKeyToken() is { Length: > 0 }
                && named.Any(n => n.Name!.Equals(library.Name, StringComparison.OrdinalIgnoreCase) && n.Version != library.Version))
            .OrderBy(library => library.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>A configuration's text with a redirect of each library to its version, one it has already moved to it; null where
    /// it says so already, or reads as no configuration.</summary>
    public static string? With(string text, IReadOnlyList<AssemblyName> libraries)
    {
        XmlText xml;
        try
        {
            xml = new XmlText(text);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
        if (xml.Root.Name.LocalName != "configuration")
        {
            return null;
        }
        foreach (AssemblyName library in libraries)
        {
            string version = library.Version!.ToString();
            string range = $"0.0.0.0-{version}";
            if (Redirect(library) is { } written)
            {
                xml.SetAttribute(written, "oldVersion", range);
                xml.SetAttribute(Redirect(library)!, "newVersion", version);
                continue;
            }
            string token = Convert.ToHexStringLower(library.GetPublicKeyToken()!);
            string culture = library.CultureName is { Length: > 0 } its ? its : "neutral";
            if (xml.Root.Element("runtime") is null)
            {
                xml.Append(xml.Root, "<runtime />", ownLine: true);
            }
            if (Bindings() is null)
            {
                xml.Append(xml.Root.Element("runtime")!, $"<assemblyBinding xmlns=\"{Binding}\" />", ownLine: true);
            }
            string indent = xml.IndentIn(Bindings()!);
            xml.Append(Bindings()!, $"<dependentAssembly>{xml.NewLine}{indent}{xml.Unit}<assemblyIdentity name=\"{XmlEntities.Encode(library.Name!, '"')}\" publicKeyToken=\"{token}\" culture=\"{culture}\" />"
                + $"{xml.NewLine}{indent}{xml.Unit}<bindingRedirect oldVersion=\"{range}\" newVersion=\"{version}\" />{xml.NewLine}{indent}</dependentAssembly>", ownLine: true);
        }
        return xml.Text == text ? null : xml.Text;

        XElement? Bindings() => xml.Root.Element("runtime")?.Element(Binding + "assemblyBinding");

        XElement? Redirect(AssemblyName library) => xml.Root.Element("runtime")?.Elements(Binding + "assemblyBinding").Elements(Binding + "dependentAssembly")
            .FirstOrDefault(d => ((string?)d.Element(Binding + "assemblyIdentity")?.Attribute("name"))?.Equals(library.Name, StringComparison.OrdinalIgnoreCase) == true)
            ?.Element(Binding + "bindingRedirect");
    }
}
