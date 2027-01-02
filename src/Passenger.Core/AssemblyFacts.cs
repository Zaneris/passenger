using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Passenger.Core;

/// <summary>What a built assembly's metadata says of it, read from its file without loading it, so no process holds a
/// build's output: its <c>AssemblyMetadata</c> pairs, its informational version, the configuration it was built in,
/// whether its <c>Debuggable</c> leaves the JIT's optimizations on (none does), the assemblies it references and whether it
/// has an entry point. An attribute is known by its type's full name, whichever assembly declares it.</summary>
public sealed record AssemblyFacts(
    IReadOnlyList<(string Key, string? Value)> Metadata,
    string? InformationalVersion,
    bool Optimized,
    IReadOnlyList<(string Name, Version Version)> References,
    bool HasEntryPoint)
{
    /// <summary>The build configuration its build wrote into it (Debug); null for one whose build wrote none.</summary>
    public string? Configuration { get; init; }

    /// <summary>An assembly's facts; null for a file that is not there, holds no .NET metadata or does not read.</summary>
    public static AssemblyFacts? Read(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            using PEReader image = new(file);
            if (!image.HasMetadata)
            {
                return null;
            }
            MetadataReader metadata = image.GetMetadataReader();
            List<(string, string?)> pairs = [];
            string? informational = null;
            string? configuration = null;
            bool optimized = true;
            foreach (CustomAttributeHandle handle in metadata.GetAssemblyDefinition().GetCustomAttributes())
            {
                CustomAttribute attribute = metadata.GetCustomAttribute(handle);
                BlobReader value = metadata.GetBlobReader(attribute.Value);
                // Every attribute's value starts with its prolog, 1.
                if (value.Length < 2 || value.ReadUInt16() != 1)
                {
                    continue;
                }
                switch (TypeOf(metadata, attribute))
                {
                    case "System.Reflection.AssemblyMetadataAttribute":
                        pairs.Add((value.ReadSerializedString() ?? string.Empty, value.ReadSerializedString()));
                        break;
                    case "System.Reflection.AssemblyInformationalVersionAttribute":
                        informational = value.ReadSerializedString();
                        break;
                    case "System.Reflection.AssemblyConfigurationAttribute":
                        configuration = value.ReadSerializedString();
                        break;
                    case "System.Diagnostics.DebuggableAttribute":
                        optimized = (Modes(ref value) & DebuggableAttribute.DebuggingModes.DisableOptimizations) == 0;
                        break;
                }
            }
            List<(string, Version)> references = [.. metadata.AssemblyReferences.Select(r => metadata.GetAssemblyReference(r))
                .Select(r => (metadata.GetString(r.Name), r.Version))];
            return new AssemblyFacts(pairs, informational, optimized, references, image.PEHeaders.CorHeader is { EntryPointTokenOrRelativeVirtualAddress: not 0 })
            {
                Configuration = configuration is { Length: > 0 } ? configuration : null,
            };
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The method a program's assembly starts at, by its type's full name and its own (the compiler's, for a Main
    /// that awaits or statements of no class); null for one with none, or that does not read.</summary>
    public static (string Type, string Method)? EntryOf(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            using PEReader image = new(file);
            if (!image.HasMetadata || image.PEHeaders.CorHeader is not { EntryPointTokenOrRelativeVirtualAddress: not 0 and var token })
            {
                return null;
            }
            MetadataReader metadata = image.GetMetadataReader();
            if (MetadataTokens.EntityHandle(token) is not { Kind: HandleKind.MethodDefinition } handle)
            {
                return null;
            }
            MethodDefinition method = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
            TypeDefinition type = metadata.GetTypeDefinition(method.GetDeclaringType());
            string name = metadata.GetString(type.Name);
            return (type.Namespace.IsNil ? name : $"{metadata.GetString(type.Namespace)}.{name}", metadata.GetString(method.Name));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The types an assembly declares, each by its full name as C# writes it, without type parameters, with the length of its
    /// namespace; null for one that does not read.</summary>
    public static IReadOnlyDictionary<string, int>? TypesIn(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            using PEReader image = new(file);
            if (!image.HasMetadata)
            {
                return null;
            }
            MetadataReader metadata = image.GetMetadataReader();
            Dictionary<string, int> types = new(StringComparer.Ordinal);
            foreach (TypeDefinitionHandle handle in metadata.TypeDefinitions)
            {
                TypeDefinition type = metadata.GetTypeDefinition(handle);
                string name = Own(type);
                while (type.GetDeclaringType() is { IsNil: false } declaring)
                {
                    type = metadata.GetTypeDefinition(declaring);
                    name = $"{Own(type)}.{name}";
                }
                string space = metadata.GetString(type.Namespace);
                types.TryAdd(space.Length > 0 ? $"{space}.{name}" : name, space.Length);
            }
            return types;

            string Own(TypeDefinition type) => metadata.GetString(type.Name) is var own && own.IndexOf('`') is > 0 and int arity ? own[..arity] : own;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A Debuggable attribute's modes: one DebuggingModes (six bytes with the named arguments' count), or the older
    /// two bools (four), the second whether the JIT's optimizations are off.</summary>
    private static DebuggableAttribute.DebuggingModes Modes(ref BlobReader value)
    {
        if (value.RemainingBytes >= 6)
        {
            return (DebuggableAttribute.DebuggingModes)value.ReadInt32();
        }
        value.ReadBoolean();
        return value.ReadBoolean() ? DebuggableAttribute.DebuggingModes.DisableOptimizations : DebuggableAttribute.DebuggingModes.None;
    }

    /// <summary>An attribute's type, the type its constructor is declared in: a reference to another assembly's, a definition
    /// of this one's, or no handle where the constructor names none.</summary>
    public static EntityHandle AttributeType(MetadataReader metadata, CustomAttribute attribute) => attribute.Constructor.Kind switch
    {
        HandleKind.MemberReference => metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent,
        HandleKind.MethodDefinition => metadata.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType(),
        _ => default,
    };

    /// <summary>The full name of an attribute's type (namespace and name), declared in another assembly or in this one; null
    /// where its constructor names none.</summary>
    public static string? TypeOf(MetadataReader metadata, CustomAttribute attribute)
    {
        EntityHandle owner = AttributeType(metadata, attribute);
        return owner.Kind switch
        {
            HandleKind.TypeReference when metadata.GetTypeReference((TypeReferenceHandle)owner) is var type => $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}",
            HandleKind.TypeDefinition when metadata.GetTypeDefinition((TypeDefinitionHandle)owner) is var type => $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}",
            _ => null,
        };
    }
}
