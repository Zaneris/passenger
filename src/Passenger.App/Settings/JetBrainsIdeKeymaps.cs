using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Settings;

/// <summary>A Rider or IntelliJ IDEA install's built-in keymaps, read from its jars as those IDEs resolve them: a keymap's
/// own list, the action it takes its shortcuts from, its parent, plugins' edits, and Mac OS X 10.5+ taking $default's with
/// Ctrl and Cmd swapped. <see cref="Variable"/> names another install, so a test never reads the person's.</summary>
public static class JetBrainsIdeKeymaps
{
    /// <summary>The variable naming a Rider or IntelliJ IDEA install instead of one found on this machine.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_JETBRAINS_IDE";

    private static readonly Dictionary<string, Loaded?> Kept = new(PathNames.Comparer);
    private static readonly object KeptGate = new();
    private static readonly string[] ModifierOrder = ["meta", "control", "alt", "shift"];

    /// <summary>The keymap with its built-in parent's shortcuts under the actions it lists, where that parent can be read
    /// from <paramref name="product"/>'s install; the file as it stands where it cannot.</summary>
    public static IntelliJKeymap Resolved(string? product, IntelliJKeymap file) =>
        Of(product) is { } ide ? ide.Under(file) : file;

    /// <summary>The product folder a keymap file belongs to, walking up from the file; null where none is named.</summary>
    public static string? ProductOf(string path)
    {
        for (string? at = Path.GetDirectoryName(path); at is { Length: > 0 }; at = Path.GetDirectoryName(at))
        {
            string name = Path.GetFileName(at);
            if (name.StartsWith("Rider", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("IntelliJIdea", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("IdeaIC", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }
        return null;
    }

    /// <summary>The install for <paramref name="product"/>, or the named one; null where none is found or a test named a
    /// JetBrains folder and no install.</summary>
    private static Loaded? Of(string? product)
    {
        foreach (string ide in Candidates())
        {
            if (Load(ide) is { } loaded && (product is null || loaded.Product is null
                || string.Equals(loaded.Product, product, StringComparison.OrdinalIgnoreCase)))
            {
                return loaded;
            }
        }
        return null;
    }

    /// <summary>Each install to read: the one <see cref="Variable"/> names, else none while a test named a JetBrains folder,
    /// else those found in this system's usual places.</summary>
    private static IEnumerable<string> Candidates()
    {
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } set && Path.IsPathRooted(set))
        {
            yield return set;
            yield break;
        }
        if (Environment.GetEnvironmentVariable(JetBrainsKeymaps.Variable) is { Length: > 0 })
        {
            yield break;
        }
        foreach (string folder in InstallFolders())
        {
            if (!FoundPaths.Askable(folder) || !Directory.Exists(folder))
            {
                continue;
            }
            string canonical = PathNames.Canonical(folder);
            if (InfoPath(canonical) is not null)
            {
                yield return canonical;
            }
            foreach (string at in PathNames.FoldersUnder(canonical, sub => Depth(canonical, sub) <= 5 && !Runtime(sub)))
            {
                if (!PathNames.Same(at, canonical) && InfoPath(at) is not null)
                {
                    yield return at;
                }
            }
        }
    }

    /// <summary>Where this system keeps Rider and IntelliJ IDEA: Applications, Program Files, and Toolbox's apps.</summary>
    private static IEnumerable<string> InstallFolders()
    {
        string? home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) is { Length: > 0 } found ? found : null;
        if (OperatingSystem.IsMacOS())
        {
            yield return "/Applications";
            if (home is not null)
            {
                yield return Path.Combine(home, "Applications");
            }
        }
        else if (OperatingSystem.IsWindows())
        {
            if (Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } local)
            {
                yield return Path.Combine(local, "JetBrains", "Toolbox", "apps");
                yield return Path.Combine(local, "Programs");
            }
            if (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) is { Length: > 0 } programs)
            {
                yield return Path.Combine(programs, "JetBrains");
            }
        }
        else if (XdgFolders.Data(XdgFolders.Own) is { } data)
        {
            yield return Path.Combine(data, "JetBrains", "Toolbox", "apps");
            yield return "/opt";
        }
    }

    /// <summary>The install's keymaps, read once for its path; asks at once wait for that one read.</summary>
    private static Loaded? Load(string ide)
    {
        if (!FoundPaths.Askable(ide) || !Directory.Exists(ide))
        {
            return null;
        }
        string canonical = PathNames.Canonical(ide);
        lock (KeptGate)
        {
            if (Kept.TryGetValue(canonical, out Loaded? kept))
            {
                return kept;
            }
            return Kept[canonical] = Loaded.Read(canonical);
        }
    }

    /// <summary>The product-info.json an install keeps, on a Mac under Contents/Resources.</summary>
    private static string? InfoPath(string ide)
    {
        string mac = Path.Combine(ide, "Contents", "Resources", "product-info.json");
        if (File.Exists(mac))
        {
            return mac;
        }
        string root = Path.Combine(ide, "product-info.json");
        return File.Exists(root) ? root : null;
    }

    private static bool Runtime(string folder)
    {
        string name = Path.GetFileName(folder);
        return name.Equals("jbr", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".framework", StringComparison.OrdinalIgnoreCase);
    }

    private static int Depth(string root, string at)
    {
        string? relative = PathNames.Relative(at, root);
        return relative is null or "." or "" ? 0 : relative.Split('/').Length;
    }

    /// <summary>A keystroke as Mac OS X 10.5+ takes it from $default, Ctrl and Cmd swapped; a modifier's double tap stays.</summary>
    private static string Swapped(string text)
    {
        string[] parts = text.Split(" , ");
        if (parts.Length == 2 && parts[0] == parts[1] && parts[0].Split(' ').Length == 1)
        {
            return text;
        }
        return string.Join(" , ", parts.Select(SwapPart));
    }

    private static string SwapPart(string part)
    {
        string[] words = [.. part.Split(' ').Select(w => w is "control" ? "meta" : w is "meta" ? "control" : w)];
        HashSet<string> modifiers = [.. words.Where(w => ModifierOrder.Contains(w, StringComparer.Ordinal))];
        return string.Join(' ', [.. ModifierOrder.Where(modifiers.Contains), .. words.Where(w => !ModifierOrder.Contains(w, StringComparer.Ordinal))]);
    }

    /// <summary>One install's built-in keymaps, each action's own list, parents, and the action a shortcut is taken from.</summary>
    private sealed class Loaded
    {
        private readonly Dictionary<string, string?> parents;
        private readonly Dictionary<string, Dictionary<string, List<string>>> own;
        private readonly Dictionary<string, string> bound;

        private Loaded(string? product, Dictionary<string, string?> parents, Dictionary<string, Dictionary<string, List<string>>> own,
            Dictionary<string, string> bound)
        {
            Product = product;
            this.parents = parents;
            this.own = own;
            this.bound = bound;
        }

        /// <summary>The product folder this install writes, from product-info.json; null where it names none.</summary>
        public string? Product { get; }

        /// <summary>The install's keymaps; null where they cannot be read.</summary>
        public static Loaded? Read(string ide)
        {
            Dictionary<string, string?> parents = new(StringComparer.Ordinal);
            Dictionary<string, Dictionary<string, List<string>>> own = new(StringComparer.Ordinal);
            Dictionary<string, string> bound = new(StringComparer.Ordinal);
            List<(string Action, XElement Shortcut)> edits = [];
            foreach (string jar in Jars(ide))
            {
                ReadJar(jar, parents, own, bound, edits);
            }
            if (own.Count == 0)
            {
                return null;
            }
            Loaded loaded = new(ProductName(ide), parents, own, bound);
            loaded.Apply(edits);
            return loaded;
        }

        /// <summary>The file with its parent's resolved shortcuts under the actions it lists.</summary>
        public IntelliJKeymap Under(IntelliJKeymap file)
        {
            if (file.Parent is not { Length: > 0 } parent || !own.ContainsKey(parent))
            {
                return file with { BuiltInParents = Parents() };
            }
            Dictionary<string, IntelliJKeymapAction> listed = [];
            foreach (IntelliJKeymapAction action in file.Actions)
            {
                listed[action.Id] = action;
            }
            HashSet<string> ids = [.. listed.Keys];
            HashSet<string> seen = new(StringComparer.Ordinal);
            for (string? at = parent; at is { Length: > 0 } && seen.Add(at); at = parents.GetValueOrDefault(at))
            {
                if (own.TryGetValue(at, out Dictionary<string, List<string>>? actions))
                {
                    ids.UnionWith(actions.Keys);
                }
            }
            List<IntelliJKeymapAction> effective = [];
            foreach (string id in ids)
            {
                if (listed.TryGetValue(id, out IntelliJKeymapAction? mine))
                {
                    effective.Add(mine);
                }
                else if (Resolve(parent, id) is { } shortcuts)
                {
                    effective.Add(new IntelliJKeymapAction(id, shortcuts));
                }
            }
            return file with { Effective = effective, BuiltInParents = Parents() };
        }

        private Dictionary<string, string> Parents()
        {
            Dictionary<string, string> found = new(StringComparer.Ordinal);
            foreach ((string name, string? parent) in parents)
            {
                if (parent is { Length: > 0 })
                {
                    found[name] = parent;
                }
            }
            return found;
        }

        /// <summary>An action's shortcuts in a keymap: its own list, the action it takes them from, else its parent's, Mac OS X
        /// 10.5+ swapping Ctrl and Cmd; null where the keymap and its parents never name it.</summary>
        private List<string>? Resolve(string? keymap, string action)
        {
            if (keymap is null || !own.ContainsKey(keymap))
            {
                return null;
            }
            if (own[keymap].TryGetValue(action, out List<string>? listed))
            {
                return [.. listed];
            }
            if (bound.TryGetValue(action, out string? from) && own[keymap].TryGetValue(from, out List<string>? taken))
            {
                return [.. taken];
            }
            if (Resolve(parents.GetValueOrDefault(keymap), action) is not { } inherited)
            {
                return null;
            }
            return keymap == "Mac OS X 10.5+" ? [.. inherited.Select(Swapped)] : inherited;
        }

        private void Apply(List<(string Action, XElement Shortcut)> edits)
        {
            foreach ((string action, XElement element) in edits)
            {
                if (element.Attribute("keymap")?.Value is not { Length: > 0 } keymap || !own.ContainsKey(keymap))
                {
                    continue;
                }
                List<string> listed = own[keymap].TryGetValue(action, out List<string>? had) ? had
                    : own[keymap][action] = [.. Resolve(keymap, action) ?? []];
                string? written = IntelliJKeymapFile.Written(element);
                if (element.Attribute("remove")?.Value == "true")
                {
                    listed.RemoveAll(s => s == written);
                }
                else
                {
                    if (element.Attribute("replace-all")?.Value == "true")
                    {
                        listed.Clear();
                    }
                    if (written is not null && !listed.Contains(written, StringComparer.Ordinal))
                    {
                        listed.Add(written);
                    }
                }
            }
        }

        private static void ReadJar(string jar, Dictionary<string, string?> parents, Dictionary<string, Dictionary<string, List<string>>> own,
            Dictionary<string, string> bound, List<(string Action, XElement Shortcut)> edits)
        {
            try
            {
                using ZipEntries zip = ZipEntries.Open(jar);
                foreach (ZipEntry entry in zip.Entries)
                {
                    if (!entry.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    string text;
                    try
                    {
                        text = entry.Text(ZipEntries.MostManifest);
                    }
                    catch (Exception error) when (error is IOException or InvalidDataException or PastMostException)
                    {
                        continue;
                    }
                    if (entry.Path.StartsWith("keymaps/", StringComparison.Ordinal) && entry.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    {
                        ReadKeymap(text, parents, own);
                    }
                    else if (text.Contains("use-shortcut-of", StringComparison.Ordinal) || text.Contains("-shortcut", StringComparison.Ordinal))
                    {
                        ReadPlugin(text, bound, edits);
                    }
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
            }
        }

        private static void ReadKeymap(string text, Dictionary<string, string?> parents, Dictionary<string, Dictionary<string, List<string>>> own)
        {
            try
            {
                IntelliJKeymap keymap = IntelliJKeymapFile.Read(text);
                parents[keymap.Name] = keymap.Parent;
                Dictionary<string, List<string>> actions = new(StringComparer.Ordinal);
                foreach (IntelliJKeymapAction action in keymap.Actions)
                {
                    actions[action.Id] = [.. action.Shortcuts];
                }
                own[keymap.Name] = actions;
            }
            catch (MalformedException)
            {
            }
        }

        private static void ReadPlugin(string text, Dictionary<string, string> bound, List<(string Action, XElement Shortcut)> edits)
        {
            try
            {
                using XmlReader reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    IgnoreComments = true,
                });
                XDocument document = XDocument.Load(reader);
                foreach (XElement action in document.Descendants().Where(e => e.Name.LocalName is "action" or "group"))
                {
                    if ((string?)action.Attribute("id") is not { Length: > 0 } id)
                    {
                        continue;
                    }
                    if ((string?)action.Attribute("use-shortcut-of") is { Length: > 0 } from)
                    {
                        bound[id] = from;
                    }
                    foreach (XElement shortcut in action.Elements().Where(e => e.Name.LocalName.EndsWith("-shortcut", StringComparison.Ordinal)))
                    {
                        edits.Add((id, shortcut));
                    }
                }
            }
            catch (XmlException)
            {
            }
        }

        private static IEnumerable<string> Jars(string ide)
        {
            string root = Directory.Exists(Path.Combine(ide, "Contents")) ? Path.Combine(ide, "Contents") : ide;
            if (!FoundPaths.Askable(root) || !Directory.Exists(root))
            {
                yield break;
            }
            string canonical = PathNames.Canonical(root);
            List<string> found = [];
            foreach ((string _, IReadOnlyList<string> files) in PathNames.FilesUnder(canonical, at => PathNames.IsUnder(at, canonical) && !Runtime(at)))
            {
                found.AddRange(files.Where(f => PathNames.HasExtension(f, [".jar"])));
            }
            foreach (string jar in found.OrderBy(p => p.Contains($"{Path.DirectorySeparatorChar}lib{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(p => p, StringComparer.Ordinal))
            {
                yield return jar;
            }
        }

        private static string? ProductName(string ide)
        {
            if (InfoPath(ide) is not { } path || TextOf(path) is not { } text)
            {
                return null;
            }
            try
            {
                using JsonDocument document = JsonDocument.Parse(text);
                return JsonMembers.Text(document.RootElement, "dataDirectoryName");
            }
            catch (JsonException)
            {
                return null;
            }
        }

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
    }
}
