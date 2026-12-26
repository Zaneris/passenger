using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Passenger.Win32;

namespace Passenger.WindowsForms.Build;

/// <summary>What a package's libraries call of Windows' by themselves, which nobody answers off Windows, where the package knows no other system: one that asks which system it runs
/// on, or has a function of another's too, goes its own way there and is not told of.</summary>
internal static class Libraries
{
    /// <summary>The names by which a library asks which system it runs on, or whether something is there on it, .NET's own and those of a few that wrap it. The version of Windows
    /// alone (OSVersion.Version) is no such question.</summary>
    private static readonly HashSet<string> Questions =
        ["IsOSPlatform", "IsWindows", "IsWindowsVersionAtLeast", "IsLinux", "IsMacOS", "get_Platform", "get_OSDescription", "get_OperatingSystem", "get_RuntimeIdentifier", "get_IsSupported"];

    /// <summary>The functions of Windows' that are not there and that somebody who uses the package's libraries can come to, each with the library of Windows' it is in, in the order of
    /// their names; none for a package that knows other systems.</summary>
    public static IReadOnlyList<(string Function, string Library)> Lacking(IEnumerable<PEReader> package, HashSet<string> answered)
    {
        List<(string Function, string Library)> lacking = [];
        foreach (PEReader library in package.Where(each => each.HasMetadata))
        {
            MetadataReader metadata = library.GetMetadataReader();
            Dictionary<int, (string Function, string Library)> imports = Imported(metadata);
            if (metadata.MemberReferences.Any(each => Questions.Contains(metadata.GetString(metadata.GetMemberReference(each).Name))) || imports.Values.Any(each => IsAnotherSystems(each.Library)))
            {
                return [];
            }
            Dictionary<int, (string Function, string Library)> gone = imports.Where(each => WindowsLibraries.IsWindows(each.Value.Library) && !answered.Contains(each.Value.Function)).ToDictionary();
            lacking.AddRange(gone.Count == 0 ? [] : Reached(library, metadata).Where(gone.ContainsKey).Select(token => gone[token]));
        }
        return [.. lacking.Distinct().OrderBy(each => each.Function, StringComparer.Ordinal)];
    }

    /// <summary>The functions a library declares of others, by their places in it.</summary>
    private static Dictionary<int, (string Function, string Library)> Imported(MetadataReader metadata)
    {
        Dictionary<int, (string, string)> found = [];
        foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
        {
            MethodDefinition method = metadata.GetMethodDefinition(handle);
            if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0 && method.GetImport() is { Module.IsNil: false } import)
            {
                found[MetadataTokens.GetToken(handle)] = (metadata.GetString(import.Name), metadata.GetString(metadata.GetModuleReference(import.Module).Name));
            }
        }
        return found;
    }

    /// <summary>Whether a library is named as one of Linux' or macOS' is (<c>libc</c>, <c>/usr/lib/libobjc.dylib</c>).</summary>
    private static bool IsAnotherSystems(string library) => library.StartsWith("lib", StringComparison.Ordinal) || library.Contains('/') || library.EndsWith(".so", StringComparison.Ordinal) || library.EndsWith(".dylib", StringComparison.Ordinal);

    /// <summary>The methods, by their places, that code outside the library can come to: from those it offers, those .NET calls by itself (a virtual one, a type's own start) and by
    /// all these call or take the address of. Many libraries declare functions nothing of theirs comes to.</summary>
    private static HashSet<int> Reached(PEReader library, MetadataReader metadata)
    {
        HashSet<int> reached = [];
        Stack<int> left = new(metadata.MethodDefinitions.Where(each => IsOffered(metadata, metadata.GetMethodDefinition(each))).Select(each => MetadataTokens.GetToken(each)));
        while (left.TryPop(out int token))
        {
            if (!reached.Add(token) || metadata.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(token)) is not { RelativeVirtualAddress: not 0 } method || (method.Attributes & MethodAttributes.PinvokeImpl) != 0)
            {
                continue;
            }
            byte[] code = library.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
            foreach ((int at, OpCode does) in Instructions.Of(code).Where(each => each.Does.OperandType is OperandType.InlineMethod or OperandType.InlineTok))
            {
                EntityHandle named = MetadataTokens.EntityHandle(BitConverter.ToInt32(code, at + does.Size));
                if (named.Kind == HandleKind.MethodSpecification)
                {
                    named = metadata.GetMethodSpecification((MethodSpecificationHandle)named).Method;
                }
                if (named.Kind == HandleKind.MemberReference)
                {
                    // A method of the library's own generic type, by the type as it is made there.
                    foreach (int own in Own(metadata, metadata.GetMemberReference((MemberReferenceHandle)named)))
                    {
                        left.Push(own);
                    }
                }
                else if (named.Kind == HandleKind.MethodDefinition)
                {
                    left.Push(MetadataTokens.GetToken(named));
                }
            }
        }
        return reached;
    }

    private static bool IsOffered(MetadataReader metadata, MethodDefinition method)
    {
        if ((method.Attributes & MethodAttributes.Virtual) != 0 || metadata.GetString(method.Name) == ".cctor")
        {
            return true;
        }
        if ((method.Attributes & MethodAttributes.MemberAccessMask) is not (MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem))
        {
            return false;
        }
        for (TypeDefinitionHandle type = method.GetDeclaringType(); !type.IsNil; type = metadata.GetTypeDefinition(type).GetDeclaringType())
        {
            if ((metadata.GetTypeDefinition(type).Attributes & TypeAttributes.VisibilityMask) is not (TypeAttributes.Public or TypeAttributes.NestedPublic or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem))
            {
                return false;
            }
        }
        return true;
    }

    private static IEnumerable<int> Own(MetadataReader metadata, MemberReference member)
    {
        if (member.Parent.Kind != HandleKind.TypeSpecification)
        {
            return [];
        }
        string name = metadata.GetString(member.Name);
        BlobReader made = metadata.GetBlobReader(metadata.GetTypeSpecification((TypeSpecificationHandle)member.Parent).Signature);
        return made.ReadSignatureTypeCode() == SignatureTypeCode.GenericTypeInstance && made.ReadCompressedInteger() is not 0 && made.ReadTypeHandle() is { Kind: HandleKind.TypeDefinition } type
            ? metadata.GetTypeDefinition((TypeDefinitionHandle)type).GetMethods().Where(each => metadata.GetString(metadata.GetMethodDefinition(each).Name) == name).Select(each => MetadataTokens.GetToken(each)) : [];
    }
}
