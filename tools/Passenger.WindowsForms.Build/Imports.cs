using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Win32;

namespace Passenger.WindowsForms.Build;

/// <summary>The functions of Windows' an app calls by hand (DllImport). Most are there twice, for letters of one byte and of two, by an A or a W at the name's end,
/// which .NET adds on Windows alone. Elsewhere an import is given the one of two wherever .NET turns each of its texts, and the one of one where the app takes one apart
/// itself, as it is there for what .NET reads back beside that. Which of an assembly's imports have to say so is found here, with what they hand over.</summary>
internal static class Imports
{
    /// <summary>An import to be given another name, and letters of two bytes where it is wide.</summary>
    /// <param name="Row">Its place in the assembly's list of them, from 1.</param>
    /// <param name="Structures">What it hands over whose own texts go with it.</param>
    /// <param name="Texts">Its arguments, and its structures' fields, that say themselves that they are of one byte a letter or as the system has them.</param>
    /// <param name="Left">Why it is left as it is, where it needs a function of one byte a letter that isn't there; null where it isn't.</param>
    public sealed record Import(int Row, MethodDefinitionHandle Method, string Was, string Name, bool IsWide, IReadOnlyList<TypeDefinitionHandle> Structures, IReadOnlyList<EntityHandle> Texts, string? Left = null);

    /// <summary>An import of a function that is there for both kinds of letters, and what it hands over.</summary>
    private sealed record Paired(int Row, MethodDefinitionHandle Method, string Was, string Stem, bool IsOne, bool IsApart, Handed Handed);

    public static IEnumerable<Import> In(MetadataReader metadata, Answered answered)
    {
        int row = 0;
        List<Paired> paired = [];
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
            bool saysOne = name.EndsWith('A') && answered.Has(name[..^1] + "W");
            string stem = saysOne ? name[..^1] : name;
            if (!answered.Has(stem + "W"))
            {
                if (letters == MethodImportAttributes.CharSetAuto && answered.Has(name) && Handed.By(metadata, method) is var system)
                {
                    yield return new Import(row, handle, name, name, true, system.Structures, system.Texts);
                }
                continue;
            }
            if (!saysOne && (import.Attributes & MethodImportAttributes.ExactSpelling) != 0 && !answered.Has(name))
            {
                // Windows has none of this very name either.
                continue;
            }
            // By default .NET hands over letters of one byte, and those of the system where it is asked to: two on Windows.
            bool isOne = saysOne || letters is MethodImportAttributes.None or MethodImportAttributes.CharSetAnsi;
            paired.Add(new Paired(row, handle, name, stem, isOne, isOne && answered.TakesApart(stem + "W", metadata, method), Handed.By(metadata, method)));
        }
        Dictionary<TypeDefinitionHandle, string> elsewhere = Elsewhere(metadata);
        HashSet<Paired> ofOne = OfOne(paired, elsewhere);
        foreach (Paired each in paired)
        {
            string one = each.Stem + "A";
            if (!ofOne.Contains(each))
            {
                yield return new Import(each.Row, each.Method, each.Was, each.Stem + "W", true, each.Handed.Structures, each.Handed.Texts);
            }
            else if (!answered.Has(one))
            {
                string why = each.IsApart ? "it takes a text of one byte a letter apart itself"
                    : each.Handed.Lettered.First(elsewhere.ContainsKey) is var shared ? $"its {metadata.GetString(metadata.GetTypeDefinition(shared).Name)} goes to {elsewhere[shared]} with letters of one byte" : string.Empty;
                yield return new Import(each.Row, each.Method, each.Was, each.Was, false, [], [], $"{each.Was}, as {why}");
            }
            else if (answered.For(one, Handed.Turned(metadata, metadata.GetMethodDefinition(each.Method))) is var name && each.Was != name)
            {
                yield return new Import(each.Row, each.Method, each.Was, name, false, [], []);
            }
        }
    }

    /// <summary>The imports that keep letters of one byte: those whose texts the program takes apart itself, and those a structure of whose texts goes to one of them or to another
    /// maker's library, as it can only be of one kind. Each structure so found is added with where else it goes.</summary>
    private static HashSet<Paired> OfOne(IReadOnlyList<Paired> imports, Dictionary<TypeDefinitionHandle, string> elsewhere)
    {
        HashSet<Paired> found = [];
        while (imports.FirstOrDefault(each => each.IsOne && !found.Contains(each) && (each.IsApart || each.Handed.Lettered.Any(elsewhere.ContainsKey))) is { } next)
        {
            found.Add(next);
            foreach (TypeDefinitionHandle shared in next.Handed.Lettered)
            {
                elsewhere.TryAdd(shared, next.Was);
            }
        }
        return found;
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

    /// <summary>What a method hands a function: which structures of the program's own, those of them with texts of one byte a letter, and which
    /// texts it says itself are.</summary>
    private sealed record Handed(IReadOnlyList<TypeDefinitionHandle> Structures, IReadOnlyList<TypeDefinitionHandle> Lettered, IReadOnlyList<EntityHandle> Texts)
    {
        private const byte OneByte = 0x14, ByTheSystem = 0x16, InPlace = 0x17;

        public static Handed By(MetadataReader metadata, MethodDefinition method)
        {
            Kinds kinds = new();
            method.DecodeSignature(kinds, null);
            HashSet<TypeDefinitionHandle> structures = [], lettered = [], calledBack = [];
            List<EntityHandle> texts = [.. method.GetParameters().Where(each => IsOne(metadata.GetParameter(each).GetMarshallingDescriptor()))];
            foreach (TypeDefinitionHandle each in kinds.Own)
            {
                Add(each);
            }
            return new Handed([.. structures], [.. lettered], texts);

            bool IsOne(BlobHandle told) => IsOf(metadata, told, OneByte) || IsOf(metadata, told, ByTheSystem);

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
                    (bool isText, List<TypeDefinitionHandle> own) = TextIn(metadata, field);
                    if (isText && IsLettered(type))
                    {
                        lettered.Add(handle);
                    }
                    own.ForEach(Add);
                }
            }
        }

        /// <summary>Which of a method's parameters, by their places, are places for texts of one byte a letter that .NET reads back itself: in them, in a structure, or in what is called back.</summary>
        public static IReadOnlyList<int> Turned(MetadataReader metadata, MethodDefinition method)
        {
            Shapes shapes = new(metadata);
            return [.. method.DecodeSignature(shapes, null).ParameterTypes.Index().Where(each => IsTurned(each.Item)).Select(each => each.Index)];

            bool IsTurned(Shape shape) => shape.Kind == ShapeKind.Buffer || Has(shape) || (shape.Kind == ShapeKind.Callback
                && metadata.GetTypeDefinition(shape.Own).GetMethods().Select(metadata.GetMethodDefinition).Any(each => metadata.GetString(each.Name) == "Invoke" && each.DecodeSignature(shapes, null).ParameterTypes.Any(Has)));

            bool Has(Shape shape) => (shape.Kind == ShapeKind.Pointer ? shape.To! : shape) is { Kind: ShapeKind.Structure, Own: var own } && HasLetters(own, []);

            bool HasLetters(TypeDefinitionHandle handle, HashSet<TypeDefinitionHandle> seen)
            {
                TypeDefinition type = metadata.GetTypeDefinition(handle);
                return seen.Add(handle) && type.GetFields().Select(metadata.GetFieldDefinition).Where(field => (field.Attributes & FieldAttributes.Static) == 0).Select(field => TextIn(metadata, field))
                    .Any(each => (each.IsText && IsLettered(type)) || each.Own.Any(within => HasLetters(within, seen)));
            }
        }

        private static bool IsOf(MetadataReader metadata, BlobHandle told, byte kind) => !told.IsNil && metadata.GetBlobReader(told).ReadByte() == kind;

        private static bool IsLettered(TypeDefinition type) => (type.Attributes & TypeAttributes.StringFormatMask) == TypeAttributes.AnsiClass;

        /// <summary>Whether a structure's field is a text, and the types of the assembly's own it names.</summary>
        private static (bool IsText, List<TypeDefinitionHandle> Own) TextIn(MetadataReader metadata, FieldDefinition field)
        {
            Kinds of = new();
            string kind = field.DecodeSignature(of, null);
            return (kind is "System.String" or "System.Char" or "System.Char[]" or "System.Text.StringBuilder" || IsOf(metadata, field.GetMarshallingDescriptor(), InPlace), of.Own);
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
