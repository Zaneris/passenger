using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Settings;

/// <summary>A Rider or IntelliJ IDEA keymap found on this machine: the file, the product folder it belongs to, the keymap
/// as that file and its custom parents write it, and whether that product has it active.</summary>
public sealed record FoundKeymap(string Path, string Product, IntelliJKeymap Keymap, bool Active);

/// <summary>Rider's and IntelliJ IDEA's custom keymaps, found in the folders those IDEs keep them in, and a keymap file
/// the person picks. A custom keymap that takes another custom one as its parent is read with that parent's listed
/// changes under its own. <see cref="Variable"/> names another JetBrains folder, so a test never reads the person's.</summary>
public static class JetBrainsKeymaps
{
    /// <summary>The variable naming the JetBrains settings folder instead of this system's.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_JETBRAINS";

    private static readonly string[] Products = ["Rider", "IntelliJIdea", "IdeaIC"];
    private static readonly string[] ActivePlaces = ["mac", "windows", "linux"];

    /// <summary>The JetBrains settings folder: <see cref="Variable"/>'s where it names a full path, else this system's.</summary>
    public static string? Root()
    {
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } set && Path.IsPathRooted(set))
        {
            return set;
        }
        if (OperatingSystem.IsMacOS())
        {
            return Home() is { } home ? Path.Combine(home, "Library", "Application Support", "JetBrains") : null;
        }
        if (OperatingSystem.IsWindows())
        {
            return Environment.GetEnvironmentVariable("APPDATA") is { Length: > 0 } data && Path.IsPathRooted(data)
                ? Path.Combine(data, "JetBrains")
                : null;
        }
        return XdgFolders.Config(XdgFolders.Own) is { } config ? Path.Combine(config, "JetBrains") : null;
    }

    /// <summary>Each custom keymap of Rider's or IntelliJ IDEA's under <see cref="Root"/>.</summary>
    public static IReadOnlyList<FoundKeymap> Found() => Root() is { } root ? Found(root) : [];

    /// <summary>Each custom keymap of Rider's or IntelliJ IDEA's under <paramref name="root"/>, a product's settingsSync
    /// copies passed over. An unreadable file is left out.</summary>
    public static IReadOnlyList<FoundKeymap> Found(string root)
    {
        if (!FoundPaths.Askable(root) || !Directory.Exists(root))
        {
            return [];
        }
        string canonical = PathNames.Canonical(root);
        List<FoundKeymap> found = [];
        foreach (string product in PathNames.FoldersUnder(canonical, at => Enters(canonical, at)))
        {
            if (PathNames.Same(product, canonical) || !IsProduct(Path.GetFileName(product)))
            {
                continue;
            }
            string keymaps = Path.Combine(product, "keymaps");
            if (!Directory.Exists(keymaps) || !FoundPaths.Askable(keymaps))
            {
                continue;
            }
            Dictionary<string, IntelliJKeymap> siblings = Siblings(keymaps);
            string? active = ActiveName(product);
            string named = Path.GetFileName(product);
            foreach (string path in XmlFiles(keymaps))
            {
                if (ReadResolved(path, siblings) is not { } keymap)
                {
                    continue;
                }
                found.Add(new FoundKeymap(path, named, keymap, active is not null && string.Equals(keymap.Name, active, StringComparison.Ordinal)));
            }
        }
        return [.. found.OrderByDescending(k => k.Active).ThenBy(k => k.Product, StringComparer.OrdinalIgnoreCase)
            .ThenBy(k => k.Keymap.Name, Collation.Shown)];
    }

    /// <summary>The keymap a picked file holds, with any custom parent in the same folder read under it; a file that is
    /// none throws <see cref="MalformedException"/>.</summary>
    public static IntelliJKeymap Read(string path)
    {
        if (!FoundPaths.Askable(path) || TextOf(path) is not { } text)
        {
            throw new MalformedException(ImportWords.KeymapFileUnread);
        }
        IntelliJKeymap file = IntelliJKeymapFile.Read(text);
        string? folder = Path.GetDirectoryName(path);
        return folder is { Length: > 0 } && Directory.Exists(folder) ? Resolved(file, Siblings(folder)) : file;
    }

    /// <summary>Whether a walk of the JetBrains folder enters <paramref name="at"/>: the folder itself, and a Rider or
    /// IntelliJ IDEA product folder directly under it.</summary>
    private static bool Enters(string root, string at) =>
        PathNames.Same(at, root) || (Path.GetDirectoryName(at) is { } parent && PathNames.Same(parent, root) && IsProduct(Path.GetFileName(at)));

    /// <summary>Whether a folder's name is Rider's or IntelliJ IDEA's (Community's too).</summary>
    private static bool IsProduct(string name) =>
        Products.Any(product => name.StartsWith(product, StringComparison.OrdinalIgnoreCase));

    /// <summary>Each readable keymap in <paramref name="folder"/>, by the name the file gives it.</summary>
    private static Dictionary<string, IntelliJKeymap> Siblings(string folder)
    {
        Dictionary<string, IntelliJKeymap> siblings = new(StringComparer.Ordinal);
        foreach (string path in XmlFiles(folder))
        {
            if (ReadFile(path) is { } keymap)
            {
                siblings[keymap.Name] = keymap;
            }
        }
        return siblings;
    }

    /// <summary>The XML files directly in <paramref name="folder"/>.</summary>
    private static IEnumerable<string> XmlFiles(string folder)
    {
        foreach ((string _, IReadOnlyList<string> files) in PathNames.FilesUnder(folder, at => PathNames.Same(at, PathNames.Canonical(folder))))
        {
            foreach (string file in files)
            {
                if (PathNames.HasExtension(file, [".xml"]))
                {
                    yield return file;
                }
            }
        }
    }

    /// <summary>The keymap a found file holds, resolved through its custom parents; null where it cannot be read.</summary>
    private static IntelliJKeymap? ReadResolved(string path, Dictionary<string, IntelliJKeymap> siblings) =>
        ReadFile(path) is { } file ? Resolved(file, siblings) : null;

    /// <summary>A keymap file's contents; null where it cannot be read or is no keymap.</summary>
    private static IntelliJKeymap? ReadFile(string path)
    {
        if (TextOf(path) is not { } text)
        {
            return null;
        }
        try
        {
            return IntelliJKeymapFile.Read(text);
        }
        catch (MalformedException)
        {
            return null;
        }
    }

    /// <summary>A file's text; null where it cannot be read or looks binary.</summary>
    private static string? TextOf(string path)
    {
        try
        {
            return File.Exists(path) ? FileText.Load(path)?.Text : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A keymap with each custom parent's listed changes under its own, the parent then the first that is no
    /// sibling file. A cycle stops at the first keymap already in the chain.</summary>
    private static IntelliJKeymap Resolved(IntelliJKeymap file, Dictionary<string, IntelliJKeymap> siblings)
    {
        List<IntelliJKeymap> chain = [file];
        HashSet<string> seen = new(StringComparer.Ordinal) { file.Name };
        string? parent = file.Parent;
        while (parent is { Length: > 0 } && siblings.TryGetValue(parent, out IntelliJKeymap? next) && seen.Add(next.Name))
        {
            chain.Add(next);
            parent = next.Parent;
        }
        if (chain.Count == 1)
        {
            return file;
        }
        Dictionary<string, IntelliJKeymapAction> listed = new(StringComparer.Ordinal);
        List<string> unreadable = [];
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            foreach (IntelliJKeymapAction action in chain[i].Actions)
            {
                listed[action.Id] = action;
            }
            unreadable.AddRange(chain[i].Unreadable);
        }
        return new IntelliJKeymap(file.Name, parent, [.. listed.Values], unreadable);
    }

    /// <summary>The keymap a product has active, from its keymap.xml; null where none is named.</summary>
    private static string? ActiveName(string product)
    {
        foreach (string path in ActiveFiles(product))
        {
            if (TextOf(path) is not { } text)
            {
                continue;
            }
            try
            {
                using XmlReader reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    IgnoreComments = true,
                });
                XDocument document = XDocument.Load(reader);
                if (document.Descendants().FirstOrDefault(e => e.Name.LocalName == "active_keymap") is { } active
                    && (string?)active.Attribute("name") is { Length: > 0 } name)
                {
                    return name;
                }
            }
            catch (XmlException)
            {
            }
        }
        return null;
    }

    /// <summary>Where a product keeps which keymap is active: this system's options folder, then options itself.</summary>
    private static IEnumerable<string> ActiveFiles(string product)
    {
        string options = Path.Combine(product, "options");
        foreach (string place in ActivePlaces)
        {
            yield return Path.Combine(options, place, "keymap.xml");
        }
        yield return Path.Combine(options, "keymap.xml");
    }

    private static string? Home() =>
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) is { Length: > 0 } home ? home : null;
}
