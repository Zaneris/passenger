using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Passenger.Win32;

namespace Passenger.WindowsForms.Build;

/// <summary>The functions of Windows' an app calls by hand (DllImport). Most are there twice, for letters of one byte and of two, by an A or a W at the name's end,
/// which .NET adds on Windows alone; those answered elsewhere are the ones of two. Which of an assembly's imports have to say so is found here, with what
/// they hand over.</summary>
internal static class Imports
{
    private const string Entries = "Passenger.Win32.Entries", Marked = "UnmanagedCallersOnlyAttribute";

    /// <summary>An import to be given another name, and letters of two bytes where it is wide.</summary>
    /// <param name="Row">Its place in the assembly's list of them, from 1.</param>
    /// <param name="Structures">What it hands over whose own texts go with it.</param>
    /// <param name="Texts">Its arguments, and its structures' fields, that say themselves that they are of one byte a letter or as the system has them.</param>
    /// <param name="Left">Why it is left as it is: a structure of its texts goes elsewhere too, by both names; null where it isn't.</param>
    public sealed record Import(int Row, MethodDefinitionHandle Method, string Was, string Name, bool IsWide, IReadOnlyList<TypeDefinitionHandle> Structures, IReadOnlyList<EntityHandle> Texts, string? Left = null);

    /// <summary>The names of the functions answered, as Passenger.Win32 has an entry for each.</summary>
    public static HashSet<string> AnsweredBy(string answers)
    {
        using PEReader file = new(File.OpenRead(answers));
        MetadataReader metadata = file.GetMetadataReader();
        TypeDefinition entries = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition).FirstOrDefault(type => $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}" == Entries);
        return [.. entries.GetMethods().Select(metadata.GetMethodDefinition).Where(method => method.GetCustomAttributes().Any(each => Members.TypeOf(metadata, metadata.GetCustomAttribute(each))?.EndsWith("." + Marked, StringComparison.Ordinal) == true)).Select(method => metadata.GetString(method.Name))];
    }

    public static IEnumerable<Import> In(MetadataReader metadata, HashSet<string> answered)
    {
        int row = 0;
        Dictionary<TypeDefinitionHandle, string> elsewhere = Elsewhere(metadata);
        foreach (MethodDefinitionHandle handle in Forwarded(metadata))
        {
            row++;
            MethodDefinition method = metadata.GetMethodDefinition(handle);
            MethodImport import = method.GetImport();
            string name = metadata.GetString(import.Name), library = metadata.GetString(metadata.GetModuleReference(import.Module).Name);
            if (!WindowsLibraries.Has(library))
            {
                continue;
            }
            MethodImportAttributes letters = import.Attributes & MethodImportAttributes.CharSetMask;
            bool saysOne = name.EndsWith('A') && !answered.Contains(name) && !answered.Contains(name + "W");
            string stem = saysOne ? name[..^1] : name;
            // By default .NET hands over letters of one byte, and those of the system where it is asked to: two on Windows.
            bool isOne = saysOne || letters is MethodImportAttributes.None or MethodImportAttributes.CharSetAnsi;
            if (!answered.Contains(stem + "W"))
            {
                if (letters == MethodImportAttributes.CharSetAuto && answered.Contains(name) && Handed.By(metadata, method) is var system)
                {
                    yield return new Import(row, handle, name, name, true, system.Structures, system.Texts);
                }
                continue;
            }
            if (!saysOne && (import.Attributes & MethodImportAttributes.ExactSpelling) != 0 && !answered.Contains(name))
            {
                // Windows has none of this very name either.
                continue;
            }
            Handed handed = Handed.By(metadata, method);
            if (isOne && handed.HasBytes)
            {
                // The program takes the letters apart itself, so only a function of one byte a letter will do.
                if (!saysOne && answered.Contains(stem + "A"))
                {
                    yield return new Import(row, handle, name, stem + "A", false, [], []);
                }
            }
            else if (handed.Lettered.FirstOrDefault(elsewhere.ContainsKey) is { IsNil: false } shared)
            {
                yield return new Import(row, handle, name, name, false, [], [], $"{name}, as its {metadata.GetString(metadata.GetTypeDefinition(shared).Name)} goes to {elsewhere[shared]} with letters of one byte");
            }
            else
            {
                yield return new Import(row, handle, name, stem + "W", true, handed.Structures, handed.Texts);
            }
        }
    }

    /// <summary>The structures of one-byte letters that go to a library that isn't Windows' too, where their letters and their size are that library's: by which of its
    /// functions. Given two bytes a letter they would break there without a word.</summary>
    private static Dictionary<TypeDefinitionHandle, string> Elsewhere(MetadataReader metadata)
    {
        Dictionary<TypeDefinitionHandle, string> found = [];
        foreach (MethodDefinition method in Forwarded(metadata).Select(metadata.GetMethodDefinition))
        {
            MethodImport import = method.GetImport();
            string library = metadata.GetString(metadata.GetModuleReference(import.Module).Name);
            foreach (TypeDefinitionHandle each in WindowsLibraries.Has(library) ? [] : Handed.By(metadata, method).Lettered)
            {
                found.TryAdd(each, $"{metadata.GetString(import.Name)} of {library}");
            }
        }
        return found;
    }

    /// <summary>The structures that say their letters are the system's, which are of two bytes on Windows whoever reads them.</summary>
    public static IEnumerable<TypeDefinitionHandle> OfTheSystem(MetadataReader metadata) => metadata.TypeDefinitions.Where(each => metadata.GetTypeDefinition(each).Attributes is var says
        && (says & TypeAttributes.StringFormatMask) == TypeAttributes.AutoClass && (says & TypeAttributes.LayoutMask) != TypeAttributes.AutoLayout);

    /// <summary>The methods with an import, in the order of the assembly's list of those (ImplMap), which is that of the methods.</summary>
    private static IEnumerable<MethodDefinitionHandle> Forwarded(MetadataReader metadata) => metadata.MethodDefinitions.Where(each => (metadata.GetMethodDefinition(each).Attributes & MethodAttributes.PinvokeImpl) != 0 && !metadata.GetMethodDefinition(each).GetImport().Module.IsNil);

    /// <summary>What a method hands a function: whether bytes as they are, which structures of the program's own, those of them with texts of one byte a letter, and which
    /// texts it says itself are.</summary>
    private sealed record Handed(bool HasBytes, IReadOnlyList<TypeDefinitionHandle> Structures, IReadOnlyList<TypeDefinitionHandle> Lettered, IReadOnlyList<EntityHandle> Texts)
    {
        private const byte OneByte = 0x14, ByTheSystem = 0x16, InPlace = 0x17;

        public static Handed By(MetadataReader metadata, MethodDefinition method)
        {
            Kinds kinds = new();
            MethodSignature<string> signature = method.DecodeSignature(kinds, null);
            HashSet<TypeDefinitionHandle> structures = [], lettered = [], calledBack = [];
            List<EntityHandle> texts = [.. method.GetParameters().Where(each => IsOne(metadata.GetParameter(each).GetMarshallingDescriptor()))];
            foreach (TypeDefinitionHandle each in kinds.Own)
            {
                Add(each);
            }
            return new Handed(signature.ParameterTypes.Any(type => type is "System.Byte*" or "System.Byte[]" or "System.Byte&" or "System.SByte*" or "System.SByte[]" or "System.SByte&"), [.. structures], [.. lettered], texts);

            bool IsOne(BlobHandle told) => IsOf(told, OneByte) || IsOf(told, ByTheSystem);

            bool IsOf(BlobHandle told, byte kind) => !told.IsNil && metadata.GetBlobReader(told).ReadByte() == kind;

            void Add(TypeDefinitionHandle handle)
            {
                TypeDefinition type = metadata.GetTypeDefinition(handle);
                if (type.BaseType is { Kind: HandleKind.TypeReference } basis && Names.Reference(metadata, (TypeReferenceHandle)basis) == "System.MulticastDelegate")
                {
                    if (!calledBack.Add(handle))
                    {
                        return;
                    }
                    // What Windows calls back is handed structures as well.
                    foreach (MethodDefinition calls in type.GetMethods().Select(metadata.GetMethodDefinition).Where(each => metadata.GetString(each.Name) == "Invoke"))
                    {
                        Kinds back = new();
                        calls.DecodeSignature(back, null);
                        back.Own.ForEach(Add);
                    }
                    return;
                }
                if ((type.Attributes & TypeAttributes.LayoutMask) == TypeAttributes.AutoLayout || !structures.Add(handle))
                {
                    return;
                }
                foreach (FieldDefinitionHandle each in type.GetFields())
                {
                    FieldDefinition field = metadata.GetFieldDefinition(each);
                    if ((field.Attributes & FieldAttributes.Static) != 0)
                    {
                        continue;
                    }
                    if (IsOne(field.GetMarshallingDescriptor()))
                    {
                        texts.Add(each);
                    }
                    Kinds of = new();
                    string kind = field.DecodeSignature(of, null);
                    bool isText = kind is "System.String" or "System.Char" or "System.Char[]" or "System.Text.StringBuilder" || IsOf(field.GetMarshallingDescriptor(), InPlace);
                    if (isText && (type.Attributes & TypeAttributes.StringFormatMask) == TypeAttributes.AnsiClass)
                    {
                        lettered.Add(handle);
                    }
                    of.Own.ForEach(Add);
                }
            }
        }
    }

    /// <summary>Names a signature's types, and keeps those of the assembly's own.</summary>
    private sealed class Kinds : Names
    {
        public List<TypeDefinitionHandle> Own { get; } = [];

        public override string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            Own.Add(handle);
            return base.GetTypeFromDefinition(reader, handle, rawTypeKind);
        }
    }
}
