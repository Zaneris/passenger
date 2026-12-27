using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A place of the person's code that calls or names something: the file and stretch of the statement, as the build's
/// symbols have it, lines and columns from 1, and what is called, as code names it ("Query", "Engine").</summary>
public sealed record AotSite(string File, int Line, int Column, int EndLine, int EndColumn, string Called);

/// <summary>What each method of the person's own assemblies calls and names, and where, by the names the native AOT compiler's
/// graph has for it (<see cref="AotNames"/>), read from their IL and symbols.</summary>
internal sealed class AotSites
{
    /// <summary>What a place of a method calls or names: by the member's key, and by its type's where the place has the type
    /// itself in the program, as making one does and calling a member of one made elsewhere does not.</summary>
    public readonly record struct Named(AotSite Site, ulong? Member, ulong? Type);

    private readonly Dictionary<ulong, List<Named>> byMethod = [];

    /// <summary>The source files, as the build's symbols name them, each with the hash of what was compiled.</summary>
    public Dictionary<string, string> Sources { get; } = new(PathNames.Comparer);

    /// <summary>The assemblies that could be read, whose sources are here to be shown.</summary>
    public HashSet<string> Assemblies { get; } = new(PathNames.Comparer);

    public static AotSites Of(IEnumerable<string> assemblies)
    {
        AotSites sites = new();
        foreach (string assembly in assemblies)
        {
            try
            {
                sites.Read(assembly);
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
            {
                PassengerLog.Write($"{Path.GetFileName(assembly)}'s calls could not be read for what native AOT can't do: {unread.Message}");
            }
        }
        return sites;
    }

    /// <summary>What a method calls and names, by its key, in its code's order.</summary>
    public IReadOnlyList<Named> In(ulong method) => byMethod.GetValueOrDefault(method) ?? [];

    /// <summary>Adds what a method calls; an overload shares its method's key, as the compiler's graph tells them apart by a
    /// number alone.</summary>
    internal void Add(ulong method, IReadOnlyList<Named> calls) => byMethod[method] = [.. byMethod.GetValueOrDefault(method) ?? [], .. calls];

    private void Read(string assembly)
    {
        using FileStream file = new(assembly, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using PEReader module = new(file);
        if (!module.HasMetadata || !PortablePdbs.TryOpenAssociated(module, assembly, static path => File.Exists(path) ? File.OpenRead(path) : null, out MetadataReaderProvider? provider))
        {
            return;
        }
        using (provider)
        {
            MetadataReader metadata = module.GetMetadataReader(), symbols = provider.GetMetadataReader();
            Document[] sources = [.. symbols.Documents.Select(symbols.GetDocument).Where(d => File.Exists(symbols.GetString(d.Name)))];
            if (sources.Length == 0)
            {
                return;
            }
            Assemblies.Add(assembly);
            foreach (Document source in sources)
            {
                Sources[symbols.GetString(source.Name)] = Convert.ToHexString(symbols.GetBlobBytes(source.Hash));
            }
            foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
            {
                MethodDefinition method = metadata.GetMethodDefinition(handle);
                if (method.RelativeVirtualAddress == 0 || symbols.GetMethodDebugInformation(handle) is not { SequencePointsBlob.IsNil: false } lines)
                {
                    continue;
                }
                SequencePoint[] points = [.. lines.GetSequencePoints().Where(p => !p.IsHidden)];
                if (points.Length == 0)
                {
                    continue;
                }
                List<Named> named = [];
                ulong own = AotNames.OfMember(TypeName(metadata, method.GetDeclaringType()), metadata.GetString(method.Name));
                foreach ((int offset, short code, int token) in IlCalls.Naming(module.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()))
                {
                    int point = Array.FindLastIndex(points, p => p.Offset <= offset);
                    if (point >= 0 && Of(metadata, MetadataTokens.EntityHandle(token)) is var (type, member, instance))
                    {
                        named.Add(At(symbols, points[point], type, member, instance && code != OpCodes.Newobj.Value));
                    }
                }
                if (named.Count > 0)
                {
                    Add(own, named);
                }
            }
        }
    }

    private static Named At(MetadataReader symbols, SequencePoint at, string type, string? member, bool made)
    {
        // A constructor is called by its type's name.
        string simple = type[(type.LastIndexOfAny(['.', '+']) + 1)..], called = member is null or ".ctor" or ".cctor" ? simple : member;
        return new Named(new AotSite(symbols.GetString(symbols.GetDocument(at.Document).Name), at.StartLine, at.StartColumn, at.EndLine, at.EndColumn, called.Split('`')[0]),
            member is null ? null : AotNames.OfMember(type, member), made ? null : AotNames.OfType(type));
    }

    /// <summary>A member or type some IL names, by its type's full name and its own, and whether it is one of an object; null for
    /// one of no type by a name.</summary>
    private static (string Type, string? Member, bool Instance)? Of(MetadataReader metadata, EntityHandle named)
    {
        switch (named.Kind)
        {
            case HandleKind.MethodSpecification:
                return Of(metadata, metadata.GetMethodSpecification((MethodSpecificationHandle)named).Method);
            case HandleKind.MemberReference:
                MemberReference member = metadata.GetMemberReference((MemberReferenceHandle)named);
                return TypeOf(metadata, member.Parent) is { } type ? (type, metadata.GetString(member.Name), metadata.GetBlobReader(member.Signature).ReadSignatureHeader().IsInstance) : null;
            case HandleKind.MethodDefinition:
                MethodDefinition method = metadata.GetMethodDefinition((MethodDefinitionHandle)named);
                return (TypeName(metadata, method.GetDeclaringType()), metadata.GetString(method.Name), !method.Attributes.HasFlag(MethodAttributes.Static));
            case HandleKind.TypeReference or HandleKind.TypeSpecification or HandleKind.TypeDefinition:
                return TypeOf(metadata, named) is { } alone ? (alone, null, false) : null;
            default:
                return null;
        }
    }

    private static string? TypeOf(MetadataReader metadata, EntityHandle type) => type.Kind switch
    {
        HandleKind.TypeReference => TypeName(metadata, (TypeReferenceHandle)type),
        HandleKind.TypeDefinition => TypeName(metadata, (TypeDefinitionHandle)type),
        HandleKind.TypeSpecification => Generic(metadata, metadata.GetBlobReader(metadata.GetTypeSpecification((TypeSpecificationHandle)type).Signature)),
        _ => null,
    };

    /// <summary>The type a generic instance is of.</summary>
    private static string? Generic(MetadataReader metadata, BlobReader signature)
    {
        if (signature.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
        {
            return null;
        }
        signature.ReadCompressedInteger();
        return signature.ReadTypeHandle() is { Kind: not HandleKind.TypeSpecification } of ? TypeOf(metadata, of) : null;
    }

    private static string TypeName(MetadataReader metadata, TypeReferenceHandle handle)
    {
        TypeReference type = metadata.GetTypeReference(handle);
        string name = metadata.GetString(type.Name);
        return type.ResolutionScope.Kind == HandleKind.TypeReference ? $"{TypeName(metadata, (TypeReferenceHandle)type.ResolutionScope)}+{name}"
            : type.Namespace.IsNil ? name : $"{metadata.GetString(type.Namespace)}.{name}";
    }

    private static string TypeName(MetadataReader metadata, TypeDefinitionHandle handle)
    {
        TypeDefinition type = metadata.GetTypeDefinition(handle);
        string name = metadata.GetString(type.Name);
        return !type.GetDeclaringType().IsNil ? $"{TypeName(metadata, type.GetDeclaringType())}+{name}" : type.Namespace.IsNil ? name : $"{metadata.GetString(type.Namespace)}.{name}";
    }
}
