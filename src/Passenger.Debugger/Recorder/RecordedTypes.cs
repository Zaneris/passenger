using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Debugger.Interop;
using Passenger.Core;

namespace Passenger.Debugger.Recorder;

/// <summary>A value's type as a method declares it, so far as its recorded bytes are read by it: its name as a row shows it,
/// its element type, for a struct or enum the type's definition or reference in the module (a type parameter's none), a
/// managed pointer's pointee, and a generic instantiation's type arguments.</summary>
internal sealed record RecordedType(string Name, CorElementType Element, EntityHandle Type = default, RecordedType? Pointee = null, IReadOnlyList<RecordedType>? Arguments = null)
{
    /// <summary>For a type parameter, which of its type's or its method's.</summary>
    public int? Parameter { get; init; }

    public static RecordedType None { get; } = new(string.Empty, CorElementType.END);
}

/// <summary>A method's values' names and types as its metadata declares them, its this first where it has one.</summary>
internal static class RecordedTypes
{
    public static (IReadOnlyList<string> Names, IReadOnlyList<RecordedType> Types, RecordedType Returned) Of(ModuleMetadataReader module, int token)
    {
        MetadataReader reader = module.PeMetadataReader;
        MethodDefinition method = reader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(token));
        MethodSignature<RecordedType> signature;
        try
        {
            signature = method.DecodeSignature(new Provider(), null);
        }
        catch (BadImageFormatException)
        {
            return ([], [], RecordedType.None);
        }
        string[] parameters = new string[signature.ParameterTypes.Length];
        foreach (ParameterHandle handle in method.GetParameters())
        {
            Parameter parameter = reader.GetParameter(handle);
            if (parameter.SequenceNumber >= 1 && parameter.SequenceNumber <= parameters.Length)
            {
                parameters[parameter.SequenceNumber - 1] = reader.GetString(parameter.Name);
            }
        }
        List<string> names = [];
        List<RecordedType> types = [];
        if (signature.Header.IsInstance)
        {
            TypeDefinitionHandle declaring = method.GetDeclaringType();
            names.Add("this");
            types.Add(new RecordedType(MetadataTypeNames.Of(reader, declaring), CorElementType.CLASS, declaring));
        }
        for (int i = 0; i < parameters.Length; i++)
        {
            names.Add(parameters[i] ?? string.Create(CultureInfo.InvariantCulture, $"arg{i}"));
            types.Add(signature.ParameterTypes[i]);
        }
        return (names, types, signature.ReturnType);
    }

    /// <summary>A method's locals' types, as built.</summary>
    public static IReadOnlyList<RecordedType> Locals(ModuleMetadataReader module, int token) =>
        module.LocalSignature(token) is { IsNil: false } signature ? module.PeMetadataReader.GetStandaloneSignature(signature).DecodeLocalSignature(new Provider(), null) : [];

    /// <summary>The type a TypeDef's, a TypeRef's or a TypeSpec's token names, a value type of no signature taken for one.</summary>
    public static RecordedType TypeOf(ModuleMetadataReader module, int token)
    {
        MetadataReader reader = module.PeMetadataReader;
        EntityHandle handle = MetadataTokens.EntityHandle(token);
        Provider provider = new();
        return handle.Kind switch
        {
            HandleKind.TypeSpecification => reader.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(provider, null),
            HandleKind.TypeDefinition => provider.GetTypeFromDefinition(reader, (TypeDefinitionHandle)handle, (byte)SignatureTypeKind.ValueType),
            HandleKind.TypeReference => MetadataTypeNames.ElementTypeNamed(MetadataTypeNames.Of(reader, (TypeReferenceHandle)handle)) is CorElementType primitive ? new RecordedType(string.Empty, primitive)
                : provider.GetTypeFromReference(reader, (TypeReferenceHandle)handle, (byte)SignatureTypeKind.ValueType),
            _ => RecordedType.None,
        };
    }

    /// <summary>A field's type, a generic type's by the arguments its token gives.</summary>
    public static RecordedType FieldType(ModuleMetadataReader module, int token)
    {
        MetadataReader reader = module.PeMetadataReader;
        EntityHandle handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.FieldDefinition)
        {
            return reader.GetFieldDefinition((FieldDefinitionHandle)handle).DecodeSignature(new Provider(), null);
        }
        MemberReference member = reader.GetMemberReference((MemberReferenceHandle)handle);
        return Given(member.DecodeFieldSignature(new Provider(), null), ArgumentsOf(module, member.Parent), null);
    }

    /// <summary>What a call returns, by the type arguments its token gives its type and it.</summary>
    public static RecordedType Returned(ModuleMetadataReader module, int token)
    {
        MetadataReader reader = module.PeMetadataReader;
        EntityHandle handle = MetadataTokens.EntityHandle(token);
        IReadOnlyList<RecordedType>? given = null;
        if (handle.Kind == HandleKind.MethodSpecification)
        {
            MethodSpecification generic = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
            given = generic.DecodeSignature(new Provider(), null);
            handle = generic.Method;
        }
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            return Given(reader.GetMethodDefinition((MethodDefinitionHandle)handle).DecodeSignature(new Provider(), null).ReturnType, null, given);
        }
        MemberReference member = reader.GetMemberReference((MemberReferenceHandle)handle);
        return Given(member.DecodeMethodSignature(new Provider(), null).ReturnType, ArgumentsOf(module, member.Parent), given);
    }

    private static IReadOnlyList<RecordedType>? ArgumentsOf(ModuleMetadataReader module, EntityHandle parent) =>
        parent.Kind == HandleKind.TypeSpecification ? TypeOf(module, MetadataTokens.GetToken(parent)).Arguments : null;

    /// <summary>A type with a generic type's and method's parameters as given.</summary>
    private static RecordedType Given(RecordedType type, IReadOnlyList<RecordedType>? types, IReadOnlyList<RecordedType>? method)
    {
        if (type.Parameter is int number && (type.Element == CorElementType.VAR ? types : method) is { } from && number < from.Count)
        {
            return from[number];
        }
        if (type.Pointee is { } to)
        {
            to = Given(to, types, method);
            return type with { Name = to.Name, Pointee = to };
        }
        return type.Arguments is { } arguments ? type with { Arguments = [.. arguments.Select(argument => Given(argument, types, method))] } : type;
    }

    private sealed class Provider : ISignatureTypeProvider<RecordedType, object?>
    {
        public RecordedType GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.Boolean => new("bool", CorElementType.BOOLEAN),
            PrimitiveTypeCode.Char => new("char", CorElementType.CHAR),
            PrimitiveTypeCode.SByte => new("sbyte", CorElementType.I1),
            PrimitiveTypeCode.Byte => new("byte", CorElementType.U1),
            PrimitiveTypeCode.Int16 => new("short", CorElementType.I2),
            PrimitiveTypeCode.UInt16 => new("ushort", CorElementType.U2),
            PrimitiveTypeCode.Int32 => new("int", CorElementType.I4),
            PrimitiveTypeCode.UInt32 => new("uint", CorElementType.U4),
            PrimitiveTypeCode.Int64 => new("long", CorElementType.I8),
            PrimitiveTypeCode.UInt64 => new("ulong", CorElementType.U8),
            PrimitiveTypeCode.Single => new("float", CorElementType.R4),
            PrimitiveTypeCode.Double => new("double", CorElementType.R8),
            PrimitiveTypeCode.IntPtr => new("nint", CorElementType.I),
            PrimitiveTypeCode.UIntPtr => new("nuint", CorElementType.U),
            PrimitiveTypeCode.String => new("string", CorElementType.STRING),
            PrimitiveTypeCode.Object => new("object", CorElementType.OBJECT),
            PrimitiveTypeCode.Void => RecordedType.None,
            _ => new("?", CorElementType.END),
        };

        public RecordedType GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => Named(MetadataTypeNames.Of(reader, handle), handle, rawTypeKind);
        public RecordedType GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => Named(MetadataTypeNames.Of(reader, handle), handle, rawTypeKind);
        public RecordedType GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        public RecordedType GetGenericInstantiation(RecordedType genericType, ImmutableArray<RecordedType> typeArguments) =>
            genericType with
            {
                Name = $"{MetadataTypeNames.WithoutArity(genericType.Name)}<{string.Join(", ", typeArguments.Select(t => t.Name))}>",
                Arguments = typeArguments,
            };
        public RecordedType GetSZArrayType(RecordedType elementType) => new($"{elementType.Name}[]", CorElementType.SZARRAY);
        public RecordedType GetArrayType(RecordedType elementType, ArrayShape shape) => new($"{elementType.Name}[{new string(',', shape.Rank - 1)}]", CorElementType.ARRAY);
        public RecordedType GetByReferenceType(RecordedType elementType) => new(elementType.Name, CorElementType.BYREF, Pointee: elementType);
        public RecordedType GetPinnedType(RecordedType elementType) => elementType;
        public RecordedType GetModifiedType(RecordedType modifier, RecordedType unmodifiedType, bool isRequired) => unmodifiedType;
        public RecordedType GetPointerType(RecordedType elementType) => new($"{elementType.Name}*", CorElementType.PTR);
        public RecordedType GetFunctionPointerType(MethodSignature<RecordedType> signature) => new("delegate*", CorElementType.FNPTR);
        public RecordedType GetGenericMethodParameter(object? genericContext, int index) => new(string.Create(CultureInfo.InvariantCulture, $"!!{index}"), CorElementType.MVAR) { Parameter = index };
        public RecordedType GetGenericTypeParameter(object? genericContext, int index) => new(string.Create(CultureInfo.InvariantCulture, $"!{index}"), CorElementType.VAR) { Parameter = index };

        private static RecordedType Named(string name, EntityHandle handle, byte rawTypeKind) =>
            new(name.LastIndexOf('.') is int dot and >= 0 ? name[(dot + 1)..] : name, rawTypeKind == (byte)SignatureTypeKind.ValueType ? CorElementType.VALUETYPE : CorElementType.CLASS, handle);
    }
}
