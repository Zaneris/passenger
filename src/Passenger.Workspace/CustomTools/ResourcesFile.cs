using System.Text;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Workspace.CustomTools;

/// <summary>A resource of a .resx file: its name, its .NET type as code names it, and what is said of its value where .NET's own words
/// for it are known: a text itself, a character, or a word of the type's; null for none.</summary>
public sealed record ResourceEntry(string Name, string Type, string? Value)
{
    public const string Text = "System.String";
    public const string Stream = "System.IO.UnmanagedMemoryStream";
}

/// <summary>A .resx file's resources as their class has them, in the file's order; what the file keeps for a form's designer (names of
/// "$" and "&gt;&gt;") is none.</summary>
public static class ResourcesFile
{
    /// <summary>A .resx file's text read, the texts it keeps in files of their own through <paramref name="read"/> (each by its path as
    /// the .resx writes it). Throws a <see cref="CustomToolFailure"/> naming the line for one that is no .resx.</summary>
    public static IReadOnlyList<ResourceEntry> Read(string text, Func<string, string?> read)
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
        if (root.Name != "root")
        {
            throw CustomToolFailure.At(root, CustomToolWords.NotResources);
        }
        List<ResourceEntry> found = [];
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement data in root.Elements("data"))
        {
            if (data.Attribute("name")?.Value is not { Length: > 0 } name)
            {
                throw CustomToolFailure.At(data, CustomToolWords.ResourceLacksName);
            }
            if (name[0] == '$' || name.StartsWith(">>", StringComparison.Ordinal))
            {
                continue;
            }
            if (!names.Add(name))
            {
                throw CustomToolFailure.At(data, CustomToolWords.ResourceTwice(Words.Code(name)));
            }
            found.Add(Entry(name, data, read));
        }
        return found;
    }

    private static ResourceEntry Entry(string name, XElement data, Func<string, string?> read)
    {
        string value = data.Element("value")?.Value ?? string.Empty;
        string? type = data.Attribute("type")?.Value is { Length: > 0 } written ? Named(written) : null;
        if (type == "System.Resources.ResXFileRef" && value.Split(';') is [string file, string held, ..])
        {
            string kept = Named(held.Trim());
            return kept switch
            {
                ResourceEntry.Text => new ResourceEntry(name, kept, read(file.Trim()) ?? string.Empty),
                "System.IO.MemoryStream" => new ResourceEntry(name, ResourceEntry.Stream, kept),
                _ => new ResourceEntry(name, kept, OwnWord(kept, null)),
            };
        }
        if (data.Attribute("mimetype") is not null)
        {
            // An object .NET Framework wrote whole says its type only inside itself.
            return new ResourceEntry(name, type ?? "System.Object", type is null ? null : OwnWord(type, null));
        }
        return type switch
        {
            null or ResourceEntry.Text or "System.Resources.ResXNullRef" => new ResourceEntry(name, type == "System.Resources.ResXNullRef" ? "System.Object" : ResourceEntry.Text, type is null or ResourceEntry.Text ? value : null),
            _ => new ResourceEntry(name, type, OwnWord(type, value)),
        };
    }

    /// <summary>What a value of a type says it is (its ToString), where that is known without making one.</summary>
    private static string? OwnWord(string type, string? value) => type switch
    {
        "System.Drawing.Icon" => "(Icon)",
        "System.Char" or "System.Boolean" or "System.Byte" or "System.Int16" or "System.Int32" or "System.Int64" => value,
        _ => null,
    };

    /// <summary>A type's name without its assembly's.</summary>
    private static string Named(string type)
    {
        int depth = 0;
        for (int i = 0; i < type.Length; i++)
        {
            depth += type[i] switch { '[' => 1, ']' => -1, _ => 0 };
            if (type[i] == ',' && depth == 0)
            {
                return type[..i].Trim();
            }
        }
        return type.Trim();
    }
}
