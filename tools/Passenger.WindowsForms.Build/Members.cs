using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;

namespace Passenger.WindowsForms.Build;

/// <summary>A member another assembly has, as this one names it: Type.Member(arguments), what it is called on the first of them,
/// each type by its full name, so a call and what stands in for it read alike.</summary>
internal static class Members
{
    /// <summary>What a constructor is called.</summary>
    public const string Constructor = ".ctor";

    public static string? Of(MetadataReader metadata, MemberReferenceHandle handle)
    {
        MemberReference member = metadata.GetMemberReference(handle);
        if (member.GetKind() != MemberReferenceKind.Method || member.Parent.Kind != HandleKind.TypeReference)
        {
            return null;
        }
        string type = Names.Reference(metadata, (TypeReferenceHandle)member.Parent);
        MethodSignature<string> signature = member.DecodeMethodSignature(new Names(), null);
        return Written(type, metadata.GetString(member.Name), signature.ParameterTypes, signature.Header.IsInstance);
    }

    public static string Written(string type, string member, IEnumerable<string> arguments, bool isInstance) =>
        $"{type}.{member}({string.Join(",", isInstance && member != Constructor ? arguments.Prepend(type) : arguments)})";

    /// <summary>The type of an attribute named from another assembly; empty for one of this.</summary>
    public static string TypeOf(MetadataReader metadata, CustomAttribute attribute) =>
        attribute.Constructor.Kind == HandleKind.MemberReference && metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent is { Kind: HandleKind.TypeReference } parent
            ? Names.Reference(metadata, (TypeReferenceHandle)parent) : string.Empty;
}

/// <summary>Types by their full names, whichever assembly each is said to be in.</summary>
internal class Names : ISignatureTypeProvider<string, object?>, ICustomAttributeTypeProvider<string>
{
    public static string Reference(MetadataReader metadata, TypeReferenceHandle handle)
    {
        TypeReference type = metadata.GetTypeReference(handle);
        string name = metadata.GetString(type.Name);
        return type.ResolutionScope.Kind == HandleKind.TypeReference ? $"{Reference(metadata, (TypeReferenceHandle)type.ResolutionScope)}+{name}" : type.Namespace.IsNil ? name : $"{metadata.GetString(type.Namespace)}.{name}";
    }

    public virtual string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => Reference(reader, handle);

    public virtual string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
    {
        TypeDefinition type = reader.GetTypeDefinition(handle);
        return type.Namespace.IsNil ? reader.GetString(type.Name) : $"{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}";
    }

    public virtual string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) => reader.GetTypeSpecification(handle).DecodeSignature(this, context);

    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch { PrimitiveTypeCode.Object => "System.Object", PrimitiveTypeCode.String => "System.String", _ => $"System.{typeCode}" };

    public string GetSZArrayType(string elementType) => elementType + "[]";

    public string GetArrayType(string elementType, ArrayShape shape) => $"{elementType}[{new string(',', shape.Rank - 1)}]";

    public string GetByReferenceType(string elementType) => elementType + "&";

    public string GetPointerType(string elementType) => elementType + "*";

    public string GetPinnedType(string elementType) => elementType;

    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => $"{genericType}<{string.Join(",", typeArguments)}>";

    public string GetGenericMethodParameter(object? context, int index) => "!!" + index.ToString(CultureInfo.InvariantCulture);

    public string GetGenericTypeParameter(object? context, int index) => "!" + index.ToString(CultureInfo.InvariantCulture);

    public string GetFunctionPointerType(MethodSignature<string> signature) => $"method({string.Join(",", signature.ParameterTypes)})";

    public string GetSystemType() => "System.Type";

    public bool IsSystemType(string type) => type == "System.Type";

    /// <summary>A type an attribute names is written with its assembly after it.</summary>
    public string GetTypeFromSerializedName(string name) => name.Split(',')[0];

    public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
}
