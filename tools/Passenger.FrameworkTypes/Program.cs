using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace Passenger.FrameworkTypes;

/// <summary>Writes where each public type of .NET Framework's reference assemblies went in one release of modern .NET: <c>FILE
/// MAJOR MADE FRAMEWORK CORE DESKTOP PACKAGE...</c>, MADE the file's first line, which says what it was made from, and each
/// after it a NuGet package unpacked. A type modern .NET has in
/// every project is left out; the rest stand by namespace under what gives them: Windows Forms' own references, WPF's, a
/// package, or nothing, as do those Windows Forms keeps in name alone, whose every use throws. Lines of <c>+</c> name modern
/// .NET's components, whose properties a designer saves.</summary>
public static class Program
{
    /// <summary>The mark Windows Forms gives a type it keeps so that older assemblies load, never to be used.</summary>
    private const string Hollow = "WFDEV006";

    public static int Main(string[] args)
    {
        if (args is not [{ } file, { } release, { } made, { } framework, { } core, { } desktop, .. { } packages] || !int.TryParse(release, NumberStyles.None, CultureInfo.InvariantCulture, out int major))
        {
            Console.Error.WriteLine("Passenger.FrameworkTypes takes FILE MAJOR MADE FRAMEWORK CORE DESKTOP PACKAGE...");
            return 1;
        }
        // The references forward some types of .NET Framework's to packages (System.Data's SqlConnection), which no project has by itself.
        HashSet<string> inCore = [.. Libraries(Path.Combine(core, "ref")).Select(Path.GetFileNameWithoutExtension).OfType<string>()];
        HashSet<string> inDesktop = [.. inCore, .. Libraries(Path.Combine(desktop, "ref")).Select(Path.GetFileNameWithoutExtension).OfType<string>()];
        HashSet<(string, string)> everywhere = [.. Types(Libraries(Path.Combine(core, "ref")), inCore).Select(t => t.Name)];
        Dictionary<(string, string), string> places = [];
        Dictionary<string, string> profiles = XDocument.Load(Path.Combine(desktop, "data", "FrameworkList.xml")).Root!.Elements("File")
            .Where(f => (string?)f.Attribute("Type") == "Managed").ToDictionary(f => Path.GetFileName((string)f.Attribute("Path")!), f => (string?)f.Attribute("Profile") ?? string.Empty);
        foreach (string library in Libraries(Path.Combine(desktop, "ref")))
        {
            string place = profiles[Path.GetFileName(library)] == "WPF" ? "wpf" : "forms";
            foreach (((string, string) name, bool hollow) in Types([library], inDesktop))
            {
                // A type several assemblies have stands where Windows Forms has it.
                if (place == "forms" || !places.ContainsKey(name))
                {
                    places[name] = hollow ? "hollow" : place;
                }
            }
        }
        Dictionary<(string, string), string> brought = [];
        foreach (string package in packages)
        {
            // What a project of that release takes: its newest .NET no later, else what every .NET takes.
            IEnumerable<string> served = [.. Enumerable.Range(5, major - 4).Reverse().Select(m => $"net{m.ToString(CultureInfo.InvariantCulture)}.0"), "netstandard2.1", "netstandard2.0"];
            string chosen = served.Select(f => Path.Combine(package, "lib", f)).FirstOrDefault(Directory.Exists)
                ?? throw new InvalidDataException($"{package} serves no .NET {release}");
            foreach (((string, string) name, _) in Types(Directory.EnumerateFiles(chosen, "*.dll")))
            {
                brought.TryAdd(name, XDocument.Load(Directory.EnumerateFiles(package, "*.nuspec").Single()).Descendants().First(e => e.Name.LocalName == "id").Value);
            }
        }
        SortedDictionary<string, SortedDictionary<string, SortedSet<string>>> written = new(StringComparer.Ordinal);
        foreach ((string Namespace, string Name) type in Types(Libraries(Path.Combine(framework, "build"))).Select(t => t.Name).Where(t => t.Item1.Length > 0 && !everywhere.Contains(t)))
        {
            string place = places.GetValueOrDefault(type) ?? string.Empty;
            string from = brought.GetValueOrDefault(type) ?? string.Empty;
            string under = place is "hollow" ? place : place.Length + from.Length == 0 ? "gone" : $"{place} {from}".Trim();
            if (!written.TryGetValue(under, out SortedDictionary<string, SortedSet<string>>? spaces))
            {
                written[under] = spaces = new(StringComparer.Ordinal);
            }
            (spaces.TryGetValue(type.Namespace, out SortedSet<string>? names) ? names : spaces[type.Namespace] = new(StringComparer.Ordinal)).Add(type.Name);
        }
        if (written.Count(w => w.Value.Count > 0) < 4 || !written.ContainsKey("gone") || !written.ContainsKey("hollow"))
        {
            Console.Error.WriteLine($"Nothing gone, or nothing moved, from .NET Framework to .NET {release}: the packages were not read");
            return 1;
        }
        using StreamWriter writer = new(file) { NewLine = "\n" };
        writer.WriteLine($"; {made}");
        foreach ((string place, SortedDictionary<string, SortedSet<string>> spaces) in written)
        {
            writer.WriteLine($"# {place}");
            foreach ((string space, SortedSet<string> names) in spaces)
            {
                writer.WriteLine($"{space}: {string.Join(' ', names)}");
            }
        }
        foreach (IGrouping<string, string> space in Components([.. Libraries(Path.Combine(core, "ref")), .. Libraries(Path.Combine(desktop, "ref"))]).GroupBy(c => c.Item1, c => c.Item2).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            writer.WriteLine($"+ {space.Key}: {string.Join(' ', space.Distinct().Order(StringComparer.Ordinal))}");
        }
        HashSet<string> spacesThere = [.. everywhere.Select(t => t.Item1)];
        writer.WriteLine($"! {string.Join(' ', written.Values.SelectMany(s => s.Keys).Where(s => !spacesThere.Contains(s)).Distinct().Order(StringComparer.Ordinal))}");
        Console.WriteLine(string.Join("; ", written.Select(w => $"{w.Key} {w.Value.Sum(s => s.Value.Count)}")));
        return 0;
    }

    private static IEnumerable<string> Libraries(string folder) => Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories);

    /// <summary>The public types of assemblies and those they forward, each by its namespace and name, its arity left off, with
    /// whether it is kept in name alone. A type forwarded to an assembly not <paramref name="among"/> those there is left out.</summary>
    private static IEnumerable<((string, string) Name, bool Hollow)> Types(IEnumerable<string> libraries, HashSet<string>? among = null)
    {
        foreach (string library in libraries)
        {
            using PEReader image = new(File.OpenRead(library));
            if (!image.HasMetadata)
            {
                continue;
            }
            MetadataReader reader = image.GetMetadataReader();
            List<((string, string), bool)> found = [];
            foreach (TypeDefinition type in reader.TypeDefinitions.Select(reader.GetTypeDefinition))
            {
                if ((type.Attributes & System.Reflection.TypeAttributes.VisibilityMask) == System.Reflection.TypeAttributes.Public)
                {
                    found.Add((Named(reader, type.Namespace, type.Name), type.GetCustomAttributes().Any(a => Holds(reader, a))));
                }
            }
            found.AddRange(reader.ExportedTypes.Select(reader.GetExportedType).Where(t => t.IsForwarder && t.Implementation.Kind == HandleKind.AssemblyReference
                && among?.Contains(reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)t.Implementation).Name)) != false).Select(t => (Named(reader, t.Namespace, t.Name), false)));
            foreach (((string, string), bool) type in found)
            {
                yield return type;
            }
        }
    }

    /// <summary>The public classes a designer takes as components: those that are System.ComponentModel.IComponent, by themselves
    /// or by what they derive from.</summary>
    private static IEnumerable<(string, string)> Components(IReadOnlyList<string> libraries)
    {
        Dictionary<(string, string), ((string, string) Base, bool Is, bool Public)> classes = [];
        foreach (string library in libraries)
        {
            using PEReader image = new(File.OpenRead(library));
            MetadataReader reader = image.GetMetadataReader();
            foreach (TypeDefinition type in reader.TypeDefinitions.Select(reader.GetTypeDefinition).Where(t => !t.IsNested))
            {
                classes.TryAdd(Named(reader, type.Namespace, type.Name), (Of(reader, type.BaseType),
                    type.GetInterfaceImplementations().Any(i => Of(reader, reader.GetInterfaceImplementation(i).Interface) == ("System.ComponentModel", "IComponent")),
                    type.Attributes.HasFlag(System.Reflection.TypeAttributes.Public) && !type.Attributes.HasFlag(System.Reflection.TypeAttributes.Interface)));
            }
        }
        return classes.Where(c => c.Value.Public && Is(c.Key)).Select(c => c.Key);

        bool Is((string, string) name) => classes.TryGetValue(name, out ((string, string) Base, bool Is, bool Public) type) && (type.Is || (type.Base != name && Is(type.Base)));
    }

    private static (string, string) Of(MetadataReader reader, EntityHandle type) => type.Kind switch
    {
        HandleKind.TypeReference when reader.GetTypeReference((TypeReferenceHandle)type) is var named => Named(reader, named.Namespace, named.Name),
        HandleKind.TypeDefinition when !type.IsNil && reader.GetTypeDefinition((TypeDefinitionHandle)type) is var made => Named(reader, made.Namespace, made.Name),
        _ => default,
    };

    private static (string, string) Named(MetadataReader reader, StringHandle space, StringHandle name) => (reader.GetString(space), reader.GetString(name).Split('`')[0]);

    /// <summary>Whether an attribute's values hold the mark of a type kept in name alone.</summary>
    private static bool Holds(MetadataReader reader, CustomAttributeHandle attribute) =>
        reader.GetBlobBytes(reader.GetCustomAttribute(attribute).Value).AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(Hollow)) >= 0;
}
