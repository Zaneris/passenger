using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Core;

namespace Passenger.Debugger.Recorder;

/// <summary>Each module's plan, written into the region as the module loads, before any of its code runs: the methods the
/// recorder hooks, those of the person's own code a recording takes (<see cref="ModuleMetadataReader.RecordedMethodTokens"/>,
/// the async methods' starts and their state machines' runs), and how each of a call's values is copied, read from the
/// method's signature.</summary>
internal static class RecorderPlans
{
    /// <summary>A value's kind and the size it reads, as the plan writes it.</summary>
    internal readonly record struct Shape(RecorderLayout.ValueKind Kind, byte Size);

    /// <summary>Writes the plan of a module whose image is at <paramref name="imageBase"/>: its methods' rows indexed, each
    /// recorded one's shape, <paramref name="also"/> among its flags; its entry in the module table, which the functions the
    /// recorder hooks by it name, or null where the region has no room left, the module then unrecorded.</summary>
    public static uint? Write(RecorderRegion region, ulong imageBase, ModuleMetadataReader module, IEnumerable<int> tokens, IEnumerable<ModuleMetadataReader.AsyncMethod> asyncMethods,
        RecorderLayout.PlanFlags also = RecorderLayout.PlanFlags.None)
    {
        MetadataReader reader = module.PeMetadataReader;
        int methods = reader.GetTableRowCount(TableIndex.MethodDef);
        uint used = region.Read32(RecorderLayout.Header.ModulesUsed);
        if (used >= region.Read32(RecorderLayout.Header.ModulesCapacity) || methods == 0)
        {
            return null;
        }
        long plans = (long)region.Read64(RecorderLayout.Header.PlansOffset);
        long capacity = (long)region.Read64(RecorderLayout.Header.PlansCapacity);
        long next = (long)region.Read64(RecorderLayout.Header.PlansUsed);
        long index = next;
        next += methods * 4L;
        foreach (int token in tokens.Distinct())
        {
            int row = token & 0x00FF_FFFF;
            if (row < 1 || row > methods || Shapes(reader, MetadataTokens.MethodDefinitionHandle(row)) is not { } shaped)
            {
                continue;
            }
            int length = RecorderLayout.Plan.Values + 2 * shaped.Values.Length;
            if (next + length > capacity || shaped.Values.Length > byte.MaxValue)
            {
                return null;
            }
            long blob = plans + next;
            region.Write8(blob + RecorderLayout.Plan.Flags, (byte)(RecorderLayout.PlanFlags.Recorded | also | (shaped.HasThis ? RecorderLayout.PlanFlags.HasThis : 0)
                | (module.IsRuntimeAsync(token) ? RecorderLayout.PlanFlags.RuntimeAsync : 0)));
            region.Write8(blob + RecorderLayout.Plan.Count, (byte)shaped.Values.Length);
            region.Write8(blob + RecorderLayout.Plan.Return, (byte)shaped.Returned.Kind);
            region.Write8(blob + RecorderLayout.Plan.ReturnSize, shaped.Returned.Size);
            region.Write8(blob + RecorderLayout.Plan.Wanted, (byte)module.Told(token));
            for (int i = 0; i < shaped.Values.Length; i++)
            {
                region.Write8(blob + RecorderLayout.Plan.Values + 2 * i, (byte)shaped.Values[i].Kind);
                region.Write8(blob + RecorderLayout.Plan.Values + 2 * i + 1, shaped.Values[i].Size);
            }
            region.Write32(plans + index + (row - 1) * 4L, (uint)next);
            next = (next + length + 3) & ~3L;
        }
        // Each async method's state machine's MoveNext, a class's: its runs, and its builder, whose task holds what it completes with.
        foreach (ModuleMetadataReader.AsyncMethod async in asyncMethods)
        {
            int row = async.MoveNext & 0x00FF_FFFF;
            if (row < 1 || row > methods || StateMachineOf(reader, async) is not int builder)
            {
                continue;
            }
            int length = RecorderLayout.Plan.Values + 2 + 4;
            if (next + length > capacity)
            {
                return null;
            }
            long blob = plans + next;
            region.Write8(blob + RecorderLayout.Plan.Flags, (byte)(RecorderLayout.PlanFlags.Recorded | RecorderLayout.PlanFlags.HasThis | RecorderLayout.PlanFlags.StateMachine));
            region.Write8(blob + RecorderLayout.Plan.Count, 1);
            region.Write8(blob + RecorderLayout.Plan.Return, (byte)RecorderLayout.ValueKind.Skip);
            region.Write8(blob + RecorderLayout.Plan.ReturnSize, 0);
            region.Write8(blob + RecorderLayout.Plan.Values, (byte)RecorderLayout.ValueKind.Object);
            region.Write8(blob + RecorderLayout.Plan.Values + 1, 0);
            region.Write32(blob + RecorderLayout.Plan.Values + 2, (uint)builder);
            region.Write32(plans + index + (row - 1) * 4L, (uint)next);
            next = (next + length + 3) & ~3L;
        }
        region.Write64(RecorderLayout.Header.PlansUsed, (ulong)next);
        long entry = (long)region.Read64(RecorderLayout.Header.ModulesOffset) + used * (long)RecorderLayout.Module.Size;
        region.Write64(entry + RecorderLayout.Module.Base, imageBase);
        region.Write32(entry + RecorderLayout.Module.Methods, (uint)methods);
        region.Write32(entry + RecorderLayout.Module.Index, (uint)index);
        region.Write64(entry + RecorderLayout.Module.ModuleId, 0);
        region.Write32(entry + RecorderLayout.Module.Gone, 0);
        // Counted last, so the recorder finds a module only whole.
        region.Write32(RecorderLayout.Header.ModulesUsed, used + 1);
        return used;
    }

    /// <summary>Where the plan of the method of token <paramref name="token"/> of a planned module lies; null for a method not
    /// recorded.</summary>
    public static long? PlanOf(RecorderRegion region, uint module, int token)
    {
        long entry = (long)region.Read64(RecorderLayout.Header.ModulesOffset) + module * (long)RecorderLayout.Module.Size;
        long plans = (long)region.Read64(RecorderLayout.Header.PlansOffset);
        int row = token & 0x00FF_FFFF;
        return row >= 1 && row <= region.Read32(entry + RecorderLayout.Module.Methods)
            && region.Read32(plans + region.Read32(entry + RecorderLayout.Module.Index) + (row - 1) * 4L) is not 0 and uint plan ? plans + plan : null;
    }

    /// <summary>A planned module unloaded: its entry let go, so a module loaded where its image lay never takes its plan.</summary>
    public static void Unloaded(RecorderRegion region, uint module)
    {
        if (module < Math.Min(region.Read32(RecorderLayout.Header.ModulesUsed), region.Read32(RecorderLayout.Header.ModulesCapacity)))
        {
            region.Write32((long)region.Read64(RecorderLayout.Header.ModulesOffset) + module * (long)RecorderLayout.Module.Size + RecorderLayout.Module.Gone, 1);
        }
    }

    /// <summary>A method's values' shapes, its this first where it has one, and its return's; null for one whose signature
    /// cannot be read.</summary>
    internal static (bool HasThis, ImmutableArray<Shape> Values, Shape Returned)? Shapes(MetadataReader reader, MethodDefinitionHandle handle)
    {
        try
        {
            MethodDefinition method = reader.GetMethodDefinition(handle);
            MethodSignature<Shape> signature = method.DecodeSignature(new ShapeProvider(), null);
            bool hasThis = signature.Header.IsInstance;
            ImmutableArray<Shape>.Builder values = ImmutableArray.CreateBuilder<Shape>();
            if (hasThis)
            {
                values.Add(IsValueType(reader, method.GetDeclaringType()) ? new Shape(RecorderLayout.ValueKind.ThisValue, 0) : new Shape(RecorderLayout.ValueKind.Object, 0));
            }
            values.AddRange(signature.ParameterTypes);
            return (hasThis, values.ToImmutable(), signature.ReturnType);
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>The token of an async method's state machine's builder field, 0 for an async iterator's (whose items its
    /// state machine holds itself); null where the state machine is a struct, whose MoveNext runs on a copy wherever it is.</summary>
    private static int? StateMachineOf(MetadataReader reader, ModuleMetadataReader.AsyncMethod async)
    {
        TypeDefinitionHandle machine = reader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(async.MoveNext & 0x00FF_FFFF)).GetDeclaringType();
        if (IsValueType(reader, machine))
        {
            return null;
        }
        if (async.Yields is not null)
        {
            return 0;
        }
        return reader.GetTypeDefinition(machine).GetFields().FirstOrDefault(field => ModuleMetadataReader.BuilderFields.Contains(reader.GetString(reader.GetFieldDefinition(field).Name))) is { IsNil: false } builder
            ? MetadataTokens.GetToken(builder)
            : 0;
    }

    /// <summary>Whether a type is a struct or an enum: one deriving from System.ValueType or System.Enum.</summary>
    private static bool IsValueType(MetadataReader reader, TypeDefinitionHandle type)
    {
        EntityHandle baseType = reader.GetTypeDefinition(type).BaseType;
        string? named = baseType.Kind switch
        {
            HandleKind.TypeReference => MetadataTypeNames.Of(reader, (TypeReferenceHandle)baseType),
            HandleKind.TypeDefinition => MetadataTypeNames.Of(reader, (TypeDefinitionHandle)baseType),
            _ => null,
        };
        return named is "System.ValueType" or "System.Enum";
    }

    /// <summary>A signature's types as the recorder copies them: a primitive's bytes by its size, a struct's or a type
    /// parameter's as the runtime gives them, a reference as an object, a managed pointer as the value it points at where
    /// that is a primitive (its address alone otherwise).</summary>
    private sealed class ShapeProvider : ISignatureTypeProvider<Shape, object?>
    {
        private static readonly Shape Bytes = new(RecorderLayout.ValueKind.Bytes, 0);
        private static readonly Shape Object = new(RecorderLayout.ValueKind.Object, 0);

        public Shape GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.Void => new Shape(RecorderLayout.ValueKind.Skip, 0),
            PrimitiveTypeCode.String or PrimitiveTypeCode.Object => Object,
            PrimitiveTypeCode.Boolean or PrimitiveTypeCode.SByte or PrimitiveTypeCode.Byte => new Shape(RecorderLayout.ValueKind.Bytes, 1),
            PrimitiveTypeCode.Char or PrimitiveTypeCode.Int16 or PrimitiveTypeCode.UInt16 => new Shape(RecorderLayout.ValueKind.Bytes, 2),
            PrimitiveTypeCode.Int32 or PrimitiveTypeCode.UInt32 or PrimitiveTypeCode.Single => new Shape(RecorderLayout.ValueKind.Bytes, 4),
            PrimitiveTypeCode.TypedReference => Bytes,
            _ => new Shape(RecorderLayout.ValueKind.Bytes, 8),
        };

        public Shape GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => Kind(rawTypeKind);
        public Shape GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => Kind(rawTypeKind);
        public Shape GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        public Shape GetGenericInstantiation(Shape genericType, ImmutableArray<Shape> typeArguments) => genericType;
        public Shape GetSZArrayType(Shape elementType) => Object;
        public Shape GetArrayType(Shape elementType, ArrayShape shape) => Object;
        public Shape GetByReferenceType(Shape elementType) =>
            new(RecorderLayout.ValueKind.Pointee, elementType.Kind == RecorderLayout.ValueKind.Bytes ? elementType.Size : (byte)0);
        public Shape GetPinnedType(Shape elementType) => elementType;
        public Shape GetModifiedType(Shape modifier, Shape unmodifiedType, bool isRequired) => unmodifiedType;
        public Shape GetPointerType(Shape elementType) => new(RecorderLayout.ValueKind.Bytes, 8);
        public Shape GetFunctionPointerType(MethodSignature<Shape> signature) => new(RecorderLayout.ValueKind.Bytes, 8);
        public Shape GetGenericMethodParameter(object? genericContext, int index) => Bytes;
        public Shape GetGenericTypeParameter(object? genericContext, int index) => Bytes;

        /// <summary>A named type by the signature's word for it: a struct's bytes as given, else a reference.</summary>
        private static Shape Kind(byte rawTypeKind) => rawTypeKind == (byte)SignatureTypeKind.ValueType ? Bytes : Object;
    }
}
