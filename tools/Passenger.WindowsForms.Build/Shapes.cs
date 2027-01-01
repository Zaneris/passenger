using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;

namespace Passenger.WindowsForms.Build;

/// <summary>What something handed to a function is, as far as its letters go.</summary>
internal enum ShapeKind
{
    /// <summary>A number, or what is none of these.</summary>
    Plain,

    /// <summary>A letter of two bytes.</summary>
    Letter,

    Byte,

    /// <summary>An address that doesn't say of what, which may as well be a handle or a number.</summary>
    Address,

    /// <summary>An address of something said.</summary>
    Pointer,

    Structure,

    /// <summary>A place for a text that .NET turns itself.</summary>
    Buffer,

    /// <summary>What a function calls back.</summary>
    Callback,

    /// <summary>One whose size isn't known here.</summary>
    Unknown,
}

/// <summary>A type in a signature: its kind, how much room it takes in a structure, and what it points to or which of the assembly's own it is.</summary>
internal sealed record Shape(ShapeKind Kind, int Size, int Align, Shape? To = null, TypeDefinitionHandle Own = default)
{
    public static Shape Plain(int size, int? align = null) => new(ShapeKind.Plain, size, align ?? size);
}

/// <summary>A place in a structure as it lies in memory with 64 bits an address and two bytes a letter.</summary>
internal readonly record struct Place(int At, ShapeKind Kind, Shape? To);

/// <summary>Reads signatures as <see cref="Shape"/>s, and lays structures out as .NET hands them over.</summary>
internal sealed class Shapes(MetadataReader metadata) : ISignatureTypeProvider<Shape, object?>
{
    private const int AddressSize = 8;
    private const string FixedElement = "FixedElementField";

    private static readonly Dictionary<string, Shape> Known = new(StringComparer.Ordinal)
    {
        ["System.Guid"] = Shape.Plain(16, 4), ["System.Decimal"] = Shape.Plain(16, 8), ["System.Drawing.Point"] = Shape.Plain(8, 4), ["System.Drawing.Size"] = Shape.Plain(8, 4), ["System.Drawing.Rectangle"] = Shape.Plain(16, 4),
        ["System.Drawing.PointF"] = Shape.Plain(8, 4), ["System.Drawing.SizeF"] = Shape.Plain(8, 4), ["System.Drawing.RectangleF"] = Shape.Plain(16, 4), ["System.Runtime.InteropServices.ComTypes.FILETIME"] = Shape.Plain(8, 4),
    };

    /// <summary>Where each part of a structure lies, those of a structure within it among them, as far as their sizes are known.</summary>
    public IReadOnlyList<Place> PlacesOf(TypeDefinitionHandle handle)
    {
        List<Place> places = [];
        Lay(handle, 0, places, []);
        return places;
    }

    /// <summary>Lays a structure's fields out from a place on; its size and what it must begin at a multiple of, null where a field's isn't known.</summary>
    private (int Size, int Align)? Lay(TypeDefinitionHandle handle, int start, List<Place> places, HashSet<TypeDefinitionHandle> within)
    {
        TypeDefinition type = metadata.GetTypeDefinition(handle);
        TypeLayout layout = type.GetLayout();
        if (!within.Add(handle))
        {
            return null;
        }
        int pack = layout.PackingSize == 0 ? AddressSize : layout.PackingSize, at = 0, most = 1, end = 0;
        foreach (FieldDefinition field in type.GetFields().Select(metadata.GetFieldDefinition).Where(field => (field.Attributes & FieldAttributes.Static) == 0))
        {
            Shape shape = field.DecodeSignature(this, null);
            List<Place> inside = [];
            (int Size, int Align)? room = metadata.GetString(field.Name) == FixedElement ? (layout.Size, shape.Size) : RoomOf(field, shape, inside, within);
            if (room is not var (size, align) || shape.Kind == ShapeKind.Unknown && inside.Count == 0 && size == 0)
            {
                within.Remove(handle);
                return null;
            }
            align = Math.Min(Math.Max(1, align), pack);
            int given = (type.Attributes & TypeAttributes.LayoutMask) == TypeAttributes.ExplicitLayout ? field.GetOffset() : -1;
            at = given >= 0 ? given : (at + align - 1) / align * align;
            places.AddRange(inside.Count > 0 ? inside.Select(each => each with { At = start + at + each.At }) : [new Place(start + at, shape.Kind, shape.To)]);
            at += size;
            (most, end) = (Math.Max(most, align), Math.Max(end, at));
        }
        within.Remove(handle);
        return (Math.Max(layout.Size, (end + most - 1) / most * most), most);
    }

    /// <summary>The room a field takes, by what it says itself where it does; what lies inside is added where that isn't the field's own kind.</summary>
    private (int Size, int Align)? RoomOf(FieldDefinition field, Shape shape, List<Place> inside, HashSet<TypeDefinitionHandle> within)
    {
        const byte OneWord = 0x25, TextInPlace = 0x17, ArrayInPlace = 0x1E, SignedByte = 0x3, UnsignedByte = 0x4, PlainByte = 0x5;
        if (field.GetMarshallingDescriptor() is { IsNil: false } told)
        {
            BlobReader says = metadata.GetBlobReader(told);
            switch (says.ReadByte())
            {
                case TextInPlace:
                    return (says.ReadCompressedInteger() * sizeof(char), sizeof(char));
                case ArrayInPlace when says.RemainingBytes > 0:
                    int count = says.ReadCompressedInteger();
                    Shape each = shape.To ?? shape;
                    (int Size, int Align)? one = each.Kind == ShapeKind.Structure ? Lay(each.Own, 0, [], within) : (each.Size, each.Align);
                    inside.Add(new Place(0, each.Kind, null));
                    return one is var (size, align) ? (size * count, align) : null;
                case SignedByte or UnsignedByte or PlainByte:
                    return (1, 1);
                case OneWord:
                    return (2, 2);
            }
        }
        return shape.Kind == ShapeKind.Unknown ? null : shape.Kind == ShapeKind.Structure ? Lay(shape.Own, 0, inside, within) : (shape.Size, shape.Align);
    }

    public Shape GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
    {
        PrimitiveTypeCode.Char => new Shape(ShapeKind.Letter, sizeof(char), sizeof(char)),
        PrimitiveTypeCode.Byte or PrimitiveTypeCode.SByte => new Shape(ShapeKind.Byte, 1, 1),
        PrimitiveTypeCode.Int16 or PrimitiveTypeCode.UInt16 => Shape.Plain(2),
        // A truth is a whole number to Windows.
        PrimitiveTypeCode.Boolean or PrimitiveTypeCode.Int32 or PrimitiveTypeCode.UInt32 or PrimitiveTypeCode.Single => Shape.Plain(4),
        PrimitiveTypeCode.IntPtr or PrimitiveTypeCode.UIntPtr => new Shape(ShapeKind.Address, AddressSize, AddressSize),
        PrimitiveTypeCode.Void => Shape.Plain(0, 1),
        _ => Shape.Plain(AddressSize),
    };

    public Shape GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
    {
        TypeDefinition type = reader.GetTypeDefinition(handle);
        string basis = type.BaseType.Kind == HandleKind.TypeReference ? Names.Reference(reader, (TypeReferenceHandle)type.BaseType) : string.Empty;
        return basis switch
        {
            "System.MulticastDelegate" => new Shape(ShapeKind.Callback, AddressSize, AddressSize, null, handle),
            "System.Enum" => type.GetFields().Select(reader.GetFieldDefinition).First(field => (field.Attributes & FieldAttributes.Static) == 0).DecodeSignature(this, null) with { Kind = ShapeKind.Plain },
            _ => new Shape(ShapeKind.Structure, 0, 0, null, handle),
        };
    }

    public Shape GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
        Names.Reference(reader, handle) is "System.Text.StringBuilder" ? new Shape(ShapeKind.Buffer, AddressSize, AddressSize) : Known.GetValueOrDefault(Names.Reference(reader, handle)) ?? new Shape(ShapeKind.Unknown, 0, 1);

    public Shape GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) => reader.GetTypeSpecification(handle).DecodeSignature(this, context);

    public Shape GetPointerType(Shape elementType) => elementType is { Kind: ShapeKind.Plain, Size: 0 } ? GetPrimitiveType(PrimitiveTypeCode.IntPtr) : new Shape(ShapeKind.Pointer, AddressSize, AddressSize, elementType);

    public Shape GetByReferenceType(Shape elementType) => GetPointerType(elementType);

    public Shape GetSZArrayType(Shape elementType) => elementType.Kind == ShapeKind.Letter ? new Shape(ShapeKind.Buffer, AddressSize, AddressSize, elementType) : GetPointerType(elementType);

    public Shape GetArrayType(Shape elementType, ArrayShape shape) => GetPointerType(elementType);

    public Shape GetPinnedType(Shape elementType) => elementType;

    public Shape GetModifiedType(Shape modifier, Shape unmodifiedType, bool isRequired) => unmodifiedType;

    public Shape GetGenericInstantiation(Shape genericType, ImmutableArray<Shape> typeArguments) => new(ShapeKind.Unknown, 0, 1);

    public Shape GetGenericMethodParameter(object? context, int index) => new(ShapeKind.Unknown, 0, 1);

    public Shape GetGenericTypeParameter(object? context, int index) => new(ShapeKind.Unknown, 0, 1);

    public Shape GetFunctionPointerType(MethodSignature<Shape> signature) => Shape.Plain(AddressSize);
}
