using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>The documentation a framework's reference pack carries beside its reference assemblies (<c>ref/tfm/Name.xml</c>),
/// given to the runtime's own assemblies, which carry none (<see cref="RuntimeAssemblies"/>): a symbol's from the file of
/// the reference assembly declaring its type (Int32's from System.Runtime.xml, though System.Private.CoreLib holds it),
/// each file read as the server reads a reference's, once it is first asked of.</summary>
internal sealed class PackDocumentation : XmlDocumentationProvider
{
    /// <summary>Each pack's documentation, by its reference assemblies' folder.</summary>
    private static readonly ConcurrentDictionary<string, PackDocumentation> packs = new(PathNames.Comparer);

    /// <summary>The pack's reference assemblies' folder, or the one file read where this is a file's documentation.</summary>
    private readonly string path;

    private readonly bool file;

    /// <summary>Each type's documentation name (<c>System.Collections.Generic.List`1</c>) and the documentation file of the
    /// reference assembly declaring it, read once asked.</summary>
    private readonly Lazy<Dictionary<string, string>> declaring;

    /// <summary>Each documentation file's own, as asked.</summary>
    private readonly ConcurrentDictionary<string, PackDocumentation> files = new(PathNames.Comparer);

    private PackDocumentation(string path, bool file)
    {
        this.path = path;
        this.file = file;
        declaring = new(() => Declaring(path));
    }

    /// <summary>The documentation of the pack whose reference assemblies are in <paramref name="folder"/>.</summary>
    public static PackDocumentation Of(string folder) => packs.GetOrAdd(folder, f => new PackDocumentation(f, file: false));

    public override Stream GetSourceStream(CancellationToken cancellationToken) =>
        file ? new FileStream(path, FileMode.Open, FileAccess.Read) : new MemoryStream();

    public override string GetDocumentationForSymbol(string documentationMemberID, CultureInfo preferredCulture, CancellationToken cancellationToken = default)
    {
        if (file)
        {
            return base.GetDocumentationForSymbol(documentationMemberID, preferredCulture, cancellationToken);
        }
        return TypeOf(documentationMemberID) is { } type && declaring.Value.TryGetValue(type, out string? documented)
            ? files.GetOrAdd(documented, f => new PackDocumentation(f, file: true)).GetDocumentationForSymbol(documentationMemberID, preferredCulture, cancellationToken)
            : string.Empty;
    }

    public override bool Equals(object? obj) => obj is PackDocumentation other && other.file == file && PathNames.Same(other.path, path);

    public override int GetHashCode() => PathNames.Comparer.GetHashCode(path);

    /// <summary>The documentation name of the type a documentation id is of, or is a member of; null for a namespace's.</summary>
    private static string? TypeOf(string id)
    {
        if (id.Length < 3 || id[1] != ':' || id[0] == 'N')
        {
            return null;
        }
        string name = id[2..];
        int parameters = name.IndexOf('(', StringComparison.Ordinal);
        if (parameters >= 0)
        {
            name = name[..parameters];
        }
        if (id[0] == 'T')
        {
            return name;
        }
        int dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : null;
    }

    /// <summary>The documentation file of each type the folder's reference assemblies declare, by the type's documentation
    /// name; the first assembly declaring a name keeps it, and one with no file beside it is passed over.</summary>
    private static Dictionary<string, string> Declaring(string folder)
    {
        Dictionary<string, string> declared = new(StringComparer.Ordinal);
        IEnumerable<string> assemblies;
        try
        {
            assemblies = [.. Directory.EnumerateFiles(folder, "*.dll").Order(StringComparer.Ordinal)];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return declared;
        }
        foreach (string assembly in assemblies)
        {
            string documentation = Path.ChangeExtension(assembly, ".xml");
            if (!File.Exists(documentation))
            {
                continue;
            }
            try
            {
                using FileStream stream = File.OpenRead(assembly);
                using PEReader reader = new(stream);
                if (!reader.HasMetadata)
                {
                    continue;
                }
                MetadataReader metadata = reader.GetMetadataReader();
                foreach (TypeDefinitionHandle handle in metadata.TypeDefinitions)
                {
                    declared.TryAdd(NameOf(metadata, handle), documentation);
                }
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException)
            {
                // An assembly that cannot be read declares nothing here.
            }
        }
        return declared;
    }

    /// <summary>A type definition's documentation name: its namespace's, a nested type's after its declaring type's.</summary>
    private static string NameOf(MetadataReader metadata, TypeDefinitionHandle handle)
    {
        TypeDefinition type = metadata.GetTypeDefinition(handle);
        string name = metadata.GetString(type.Name);
        TypeDefinitionHandle declaring = type.GetDeclaringType();
        if (!declaring.IsNil)
        {
            return $"{NameOf(metadata, declaring)}.{name}";
        }
        string space = metadata.GetString(type.Namespace);
        return space.Length > 0 ? $"{space}.{name}" : name;
    }
}
