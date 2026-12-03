using System.Buffers.Binary;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>A recorded call's values read from the bytes the recorder copied, by the types the method declares and, for an
/// object, the type its bytes name, laid out as the runtime lays it (ICorDebugProcess5): each value as it was, its members
/// one level below as they were; a member's object, which the recorder did not copy, read as it is at the stop where no
/// garbage collection has run since, which may have moved it, and said not read otherwise. None of the program's code runs.</summary>
public partial class ManagedDebugger
{
    /// <summary>A type as recorded values read it: its name, kind, own and base fields (each its name, offset, kind and type),
    /// for an array its elements' kind and size, and for a record its printing's members (<see cref="PrintedMembers"/>).</summary>
    private sealed record ObjectLayout(string Name, CorElementType Element, IReadOnlyList<RecordedField> Fields, CorElementType ElementOf = CorElementType.END, int ElementSize = 0,
        IReadOnlyList<(string Name, RecordedField? Field)>? Printed = null)
    {
        /// <summary>For a value type, where its value lies in a box of it, past the box's type pointer; null for a reference
        /// type. Its fields' offsets are from the value's start.</summary>
        public int? Boxed { get; init; }

        /// <summary>For an enum, the metadata its members' names are read from, by which its value is shown.</summary>
        public (IMetaDataImport Metadata, mdTypeDef Token)? Enum { get; init; }
    }

    /// <summary>A field: the name a row shows (an auto-property's by the property's), its offset, kind and type, whether a
    /// row shows it (none of the compiler's own), its name as declared and its token.</summary>
    private sealed record RecordedField(string Name, uint Offset, CorElementType Kind, COR_TYPEID Type, bool Shown = true, string? Declared = null, uint Token = 0);

    /// <summary>A type's field by the name it is declared by; null for none.</summary>
    private static RecordedField? FieldNamed(ObjectLayout layout, string declared) => layout.Fields.LastOrDefault(field => (field.Declared ?? field.Name) == declared);

    /// <summary>Each type read, by its method table's address.</summary>
    private readonly Dictionary<ulong, ObjectLayout?> _layouts = [];

    /// <summary>Rows of a call's values named <paramref name="names"/>, declared as <paramref name="types"/>, from the recorded
    /// <paramref name="values"/>; a member's object read at the stop only where <paramref name="fresh"/>.</summary>
    private List<VariableInfo> RecordedRows(Capture capture, IReadOnlyList<string> names, IReadOnlyList<RecordedType> types, IReadOnlyList<RingValue> values, bool fresh)
    {
        List<VariableInfo> rows = [];
        for (int i = 0; i < values.Count && i < names.Count; i++)
        {
            RecordedType declared = i < types.Count ? types[i] : RecordedType.None;
            rows.Add(RecordedRow(capture, names[i], declared, values[i], fresh));
        }
        capture.Count += rows.Count;
        return rows;
    }

    private VariableInfo RecordedRow(Capture capture, string name, RecordedType declared, RingValue value, bool fresh)
    {
        try
        {
            return value.Kind switch
            {
                RecorderLayout.ValueKind.Object => ObjectRow(capture, name, declared, value, fresh),
                RecorderLayout.ValueKind.Pointee or RecorderLayout.ValueKind.ThisValue when (value.Flags & RecorderLayout.ValueFlags.Unread) != 0 =>
                    NotRead(name, declared.Name, DebuggerWords.RecordedUnreadable),
                RecorderLayout.ValueKind.Pointee when declared.Pointee is { } pointee && value.Bytes.Length > 0 => BytesRow(capture, name, pointee, value.Bytes, fresh),
                RecorderLayout.ValueKind.ThisValue => StructRow(capture, name, declared, value.Bytes, fresh),
                RecorderLayout.ValueKind.Bytes => BytesRow(capture, name, declared, value.Bytes, fresh),
                _ => NotRead(name, declared.Name, DebuggerWords.RecordedNotCopied),
            };
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"A recorded value of {name} was not read: {error.Message}");
            return NotRead(name, declared.Name, DebuggerWords.RecordedNotCopied);
        }
    }

    private static VariableInfo NotRead(string name, string? type, Core.Words why) =>
        new() { Name = name, Value = why.English, Failure = why, Type = type, VariablesReference = 0 };

    private static VariableInfo Row(string name, string value, string? type, int reference = 0) =>
        new() { Name = name, Value = value, Type = type, VariablesReference = reference, EvaluateName = name };

    /// <summary>A value of bytes as declared: a primitive's text, a struct's members, a type parameter's bytes as a number.</summary>
    private VariableInfo BytesRow(Capture capture, string name, RecordedType declared, byte[] bytes, bool fresh)
    {
        if (PrimitiveSize(declared.Element) is int size && bytes.Length >= size)
        {
            return Row(name, declared.Element == CorElementType.BOOLEAN ? (bytes[0] != 0 ? "true" : "false") : PrimitiveText(declared.Element, bytes.AsSpan(0, size)), declared.Name);
        }
        if (declared.Element == CorElementType.VALUETYPE)
        {
            return StructRow(capture, name, declared, bytes, fresh);
        }
        // A reference copied as its bytes alone (a runtime-async method's), or a type parameter's that may be one.
        if (bytes.Length == 8 && BinaryPrimitives.ReadUInt64LittleEndian(bytes) is var address)
        {
            if (declared.Element is CorElementType.CLASS or CorElementType.STRING or CorElementType.OBJECT or CorElementType.SZARRAY or CorElementType.ARRAY or CorElementType.GENERICINST)
            {
                return ReferenceAtStop(name, declared.Name, address, fresh);
            }
            if (declared.Element is CorElementType.VAR or CorElementType.MVAR && fresh && ObjectAtStop(name, address) is { } held)
            {
                return held;
            }
        }
        // A type parameter's: a reference in shared code, else a value of its size; read as the number its bytes make.
        return bytes.Length switch
        {
            1 or 2 or 4 or 8 => Row(name, PrimitiveText(bytes.Length switch { 1 => CorElementType.U1, 2 => CorElementType.I2, 4 => CorElementType.I4, _ => CorElementType.I8 }, bytes),
                declared.Name),
            _ => NotRead(name, declared.Name, DebuggerWords.RecordedNotCopied),
        };
    }

    /// <summary>A struct's value from its bytes, its members as they were: one of the method's own module, laid out by the
    /// runtime; a decimal as its digits.</summary>
    private VariableInfo StructRow(Capture capture, string name, RecordedType declared, byte[] bytes, bool fresh)
    {
        if (declared.Name == "decimal" || declared.Name == "Decimal" && bytes.Length >= 16)
        {
            return Row(name, DecimalOf(bytes).ToString(CultureInfo.InvariantCulture), "decimal");
        }
        return StructLayout(declared) is { } layout ? ValueRow(capture, name, layout, bytes, fresh) : Row(name, $"{{{declared.Name}}}", declared.Name);
    }

    /// <summary>A value type's value from its own bytes (a box's past its type pointer), as Variables shows it with no code
    /// run: its text where a row shows one (<see cref="ValueText"/>), else its members as they were.</summary>
    private VariableInfo ValueRow(Capture capture, string name, ObjectLayout layout, byte[] bytes, bool fresh) =>
        ValueText(layout, bytes, 0) is { } text ? Row(name, text, layout.Name) : Row(name, $"{{{layout.Name}}}", layout.Name, MembersOf(capture, layout, bytes, fresh));

    /// <summary>The text of a value type's value lying at <paramref name="at"/> in <paramref name="bytes"/>, as a row shows
    /// it: a primitive's (one boxed is a struct of its one field), a decimal's digits, an enum's names, a nullable's value or
    /// null; null for any other struct, shown by its members or its type's name, or one not copied whole.</summary>
    private string? ValueText(ObjectLayout layout, byte[] bytes, int at)
    {
        if (layout.Name == "decimal")
        {
            return at + 16 <= bytes.Length ? DecimalOf(bytes[at..]).ToString(CultureInfo.InvariantCulture) : null;
        }
        bool primitive = PrimitiveTypes.OfKeyword(layout.Name) is { IsPrimitiveValue: true };
        // A primitive's one field is its value, an enum's its underlying number.
        if (layout.Fields is [{ } only] && (primitive || only.Declared == "value__"))
        {
            string? number = PrimitiveFieldText(only, bytes, at + (int)only.Offset);
            return number is not null && layout.Enum is { } named ? GetEnumDisplayValue(named.Metadata, named.Token, number) : number;
        }
        if (layout.Name.EndsWith('?') && layout.Fields.Count == 2 && FieldNamed(layout, "hasValue") is { Kind: CorElementType.BOOLEAN } has && FieldNamed(layout, "value") is { } held)
        {
            return at + has.Offset >= bytes.Length ? null : bytes[at + (int)has.Offset] == 0 ? "null"
                : PrimitiveFieldText(held, bytes, at + (int)held.Offset)
                    ?? (held.Kind == CorElementType.VALUETYPE && LayoutOf(held.Type.token1) is { } inner ? ValueText(inner, bytes, at + (int)held.Offset) : null);
        }
        return primitive && PrimitiveSize(layout.Element) is int width && at + width <= bytes.Length ? PrimitiveText(layout.Element, bytes.AsSpan(at, width)) : null;
    }

    /// <summary>The text of a field of a primitive kind whose value lies at <paramref name="at"/>, an enum's by its names (the
    /// runtime gives an enum's field its underlying kind, its type the enum); null for another kind or one not copied whole.</summary>
    private string? PrimitiveFieldText(RecordedField field, byte[] bytes, int at)
    {
        // nint's own field is a pointer.
        CorElementType kind = field.Kind is CorElementType.PTR ? CorElementType.I : field.Kind;
        if (PrimitiveSize(kind) is not int size || at + size > bytes.Length)
        {
            return null;
        }
        string text = PrimitiveText(kind, bytes.AsSpan(at, size));
        return field.Type.token1 != 0 && LayoutOf(field.Type.token1) is { Enum: { } named } ? GetEnumDisplayValue(named.Metadata, named.Token, text) : text;
    }

    private static decimal DecimalOf(byte[] bytes)
    {
        int flags = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        int high = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4));
        ulong low = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8));
        return new decimal([(int)low, (int)(low >> 32), high, flags]);
    }

    /// <summary>A reference's value from the object's first bytes: null, a string's text, an array's length and first
    /// elements, an object's fields as they were, a boxed value as the value itself.</summary>
    private VariableInfo ObjectRow(Capture capture, string name, RecordedType declared, RingValue value, bool fresh)
    {
        if (value.Address is 0 or null || value.Bytes.Length < 8)
        {
            return Row(name, "null", declared.Name);
        }
        ulong table = BinaryPrimitives.ReadUInt64LittleEndian(value.Bytes);
        if (!OwnTable(table))
        {
            return NotRead(name, declared.Name, DebuggerWords.RecordedTypeUnknown);
        }
        if (LayoutOf(table) is not { } layout)
        {
            return Row(name, $"{{{declared.Name}}}", declared.Name);
        }
        if (layout.Boxed is int boxed)
        {
            return ValueRow(capture, name, layout, value.Bytes.Length > boxed ? value.Bytes[boxed..] : [], fresh);
        }
        if (layout.Element == CorElementType.STRING)
        {
            return Row(name, StringOf(value.Bytes, value.Cut), "string");
        }
        if (layout.Element is CorElementType.SZARRAY or CorElementType.ARRAY && value.Bytes.Length >= 16)
        {
            int length = BinaryPrimitives.ReadInt32LittleEndian(value.Bytes.AsSpan(8));
            string shown = layout.Name.EndsWith("[]", StringComparison.Ordinal) ? $"{layout.Name[..^2]}[{length}]" : $"{{{layout.Name}}}";
            return Row(name, shown, layout.Name, length > 0 ? ElementsOf(capture, layout, value.Bytes, length) : 0);
        }
        return Row(name, RecordPrinted(layout, value.Bytes, fresh, 0) ?? $"{{{layout.Name}}}", layout.Name, MembersOf(capture, layout, value.Bytes, fresh));
    }

    /// <summary>A record's text from an object's bytes as its printing writes it ("Order { Id = O-1, Quantity = 2 }"), its
    /// members' values as their ToString writes them in the invariant culture, a string or a record it refers to read at the
    /// stop where <paramref name="fresh"/>, one whose text only code gives, or not read, as <see cref="Unprinted"/>; null for
    /// an object of no record.</summary>
    private string? RecordPrinted(ObjectLayout layout, byte[] bytes, bool fresh, int nesting)
    {
        if (layout.Printed is not { } printed)
        {
            return null;
        }
        List<string> members = [];
        foreach ((string name, RecordedField? field) in printed)
        {
            members.Add($"{name} = {(field is null ? null : PrintedOf(field, bytes, fresh, nesting)) ?? Unprinted}");
        }
        return RecordText(layout.Name, members);
    }

    /// <summary>A record's member as its ToString writes it, from the record's bytes; null for a kind whose text only code
    /// gives (an enum's names, an object other than a string or a record), or one not copied or not read.</summary>
    private string? PrintedOf(RecordedField field, byte[] bytes, bool fresh, int nesting)
    {
        if (PrimitiveSize(field.Kind) is int size)
        {
            if (field.Offset + size > bytes.Length)
            {
                return null;
            }
            ReadOnlySpan<byte> value = bytes.AsSpan((int)field.Offset, size);
            return field.Kind switch
            {
                CorElementType.BOOLEAN => value[0] != 0 ? bool.TrueString : bool.FalseString,
                CorElementType.CHAR => ((char)BinaryPrimitives.ReadUInt16LittleEndian(value)).ToString(),
                _ => PrimitiveText(field.Kind, value),
            };
        }
        if (field.Kind == CorElementType.VALUETYPE)
        {
            return LayoutOf(field.Type.token1)?.Name is "decimal" && field.Offset + 16 <= bytes.Length
                ? DecimalOf(bytes[(int)field.Offset..]).ToString(CultureInfo.InvariantCulture) : null;
        }
        if (field.Kind is not (CorElementType.STRING or CorElementType.CLASS or CorElementType.GENERICINST) || field.Offset + 8 > bytes.Length)
        {
            return null;
        }
        ulong address = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan((int)field.Offset));
        if (address == 0)
        {
            return string.Empty;
        }
        if (!fresh || _process is not ICorDebugProcess5 heap || TableAt(address) is not { } layout)
        {
            return null;
        }
        return layout.Element == CorElementType.STRING ? TextAt(heap, address)
            : nesting + 1 < DisplayNesting ? RecordPrinted(layout, Read(heap, address, ExceptionBytes), fresh, nesting + 1) : null;
    }

    /// <summary>A string's text from its bytes: its length, then its characters, as many as were copied.</summary>
    private static string StringOf(byte[] bytes, bool cut)
    {
        if (bytes.Length < 12)
        {
            return "\"\"";
        }
        int length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
        int copied = Math.Min(length, (bytes.Length - 12) / 2);
        string text = new(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, char>(bytes.AsSpan(12, copied * 2)));
        return SymbolDisplay.FormatLiteral(text, quote: true) + (cut || copied < length ? "…" : string.Empty);
    }

    /// <summary>The rows of an object's or struct's fields from its bytes, as many as were copied, under a reference of the capture's.</summary>
    private int MembersOf(Capture capture, ObjectLayout layout, byte[] bytes, bool fresh)
    {
        List<VariableInfo> rows = [.. layout.Fields.Where(field => field.Shown).Select(field => FieldRow(field.Name, field, bytes, fresh))];
        capture.Count += rows.Count;
        return rows.Count == 0 ? 0 : capture.Add(rows);
    }

    /// <summary>One field's row, named <paramref name="name"/>, from an object's bytes: a primitive's text, a reference read at
    /// the stop where <paramref name="fresh"/>, a struct by its type's name.</summary>
    private VariableInfo FieldRow(string name, RecordedField field, byte[] bytes, bool fresh)
    {
        if (PrimitiveSize(field.Kind) is not null)
        {
            return PrimitiveFieldText(field, bytes, (int)field.Offset) is { } number ? Row(name, number, FieldTypeName(field)) : NotRead(name, FieldTypeName(field), DebuggerWords.RecordedNotCopied);
        }
        if (field.Kind is CorElementType.CLASS or CorElementType.STRING or CorElementType.OBJECT or CorElementType.SZARRAY or CorElementType.ARRAY or CorElementType.GENERICINST)
        {
            return field.Offset + 8 <= bytes.Length ? ReferenceAtStop(name, FieldTypeName(field), BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan((int)field.Offset)), fresh)
                : NotRead(name, FieldTypeName(field), DebuggerWords.RecordedNotCopied);
        }
        // A struct's: a decimal's digits, a nullable's value, any other by its type's name.
        if (field.Kind == CorElementType.VALUETYPE && LayoutOf(field.Type.token1) is { } held && ValueText(held, bytes, (int)field.Offset) is { } text)
        {
            return Row(name, text, held.Name);
        }
        return Row(name, $"{{{FieldTypeName(field)}}}", FieldTypeName(field));
    }

    /// <summary>An array's first elements from its bytes, each a primitive's text; other elements' kinds only by their type.</summary>
    private int ElementsOf(Capture capture, ObjectLayout layout, byte[] bytes, int length)
    {
        List<VariableInfo> rows = [];
        for (int i = 0; i < length && layout.ElementSize > 0 && 16 + (i + 1) * layout.ElementSize <= bytes.Length && rows.Count < RecordedValues; i++)
        {
            ReadOnlySpan<byte> element = bytes.AsSpan(16 + i * layout.ElementSize, layout.ElementSize);
            rows.Add(Row($"[{i}]", layout.ElementOf == CorElementType.BOOLEAN ? (element[0] != 0 ? "true" : "false") : PrimitiveText(layout.ElementOf, element), null));
        }
        if (rows.Count < length)
        {
            capture.Cut(DebuggerWords.RecordedNotCopied);
        }
        capture.Count += rows.Count;
        return rows.Count == 0 ? 0 : capture.Add(rows);
    }

    /// <summary>A member's object, read at the stop where no garbage collection ran since it was recorded: a string's text,
    /// another object's type; said not read otherwise.</summary>
    private VariableInfo ReferenceAtStop(string name, string type, ulong address, bool fresh) =>
        address == 0 ? Row(name, "null", type)
        : (fresh ? ObjectAtStop(name, address) : null) ?? NotRead(name, type, fresh ? DebuggerWords.RecordedTypeUnknown : DebuggerWords.RecordedMovedSince);

    /// <summary>The object at an address as it is at the stop: a string's text, another object's type; null where no object
    /// of a type of the runtime's lies there (<see cref="TableAt"/>).</summary>
    private VariableInfo? ObjectAtStop(string name, ulong address)
    {
        if (address == 0 || _process is not ICorDebugProcess5 heap || TableAt(address) is not { } layout)
        {
            return null;
        }
        if (layout.Element == CorElementType.STRING)
        {
            return Row(name, SymbolDisplay.FormatLiteral(TextAt(heap, address) ?? string.Empty, quote: true), "string");
        }
        return Row(name, $"{{{layout.Name}}}", layout.Name);
    }

    /// <summary>The layout of the object at an address as it is now, by the table its first word names where that is the
    /// runtime's own (<see cref="OwnTable"/>), the collector's mark bit taken off as the runtime takes it; null otherwise.</summary>
    private ObjectLayout? TableAt(ulong address) =>
        _process is ICorDebugProcess heap && (Word(heap, address) & ~1UL) is var table && OwnTable(table) ? LayoutOf(table) : null;

    /// <summary>The layout of the type a recorded copy of an object names in its first word, where that is the runtime's own
    /// (<see cref="OwnTable"/>); null otherwise.</summary>
    private ObjectLayout? RecordedLayoutOf(byte[] copy) =>
        copy.Length >= 8 && BinaryPrimitives.ReadUInt64LittleEndian(copy) is var table && OwnTable(table) ? LayoutOf(table) : null;

    /// <summary>The text of the string at an address as it is now, its first 2,048 characters; null for none there.</summary>
    private static string? TextAt(ICorDebugProcess5 heap, ulong address)
    {
        if (address == 0)
        {
            return null;
        }
        byte[] length = Read(heap, address + 8, 4);
        int count = length.Length == 4 ? Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(length), 0, 2048) : 0;
        byte[] chars = Read(heap, address + 12, count * 2);
        return new string(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, char>(chars.AsSpan(0, chars.Length / 2 * 2)));
    }

    /// <summary>Up to <paramref name="count"/> bytes of the program's memory as it is now, those the runtime could read.</summary>
    private static byte[] Read(ICorDebugProcess5 heap, ulong address, int count)
    {
        if (count <= 0 || heap is not ICorDebugProcess process)
        {
            return [];
        }
        byte[] bytes = new byte[count];
        return process.TryReadMemory(new CORDB_ADDRESS(address), (uint)count, bytes, out nuint read) is Cor.S_OK ? bytes[..(int)Math.Min(read, (nuint)count)] : [];
    }

    private string FieldTypeName(RecordedField field) =>
        field.Kind == CorElementType.STRING ? "string" : field.Type.token1 != 0 && LayoutOf(field.Type.token1) is { } layout ? layout.Name : MetadataTypeNames.PrimitiveOf(field.Kind)?.Keyword ?? "?";

    /// <summary>The layout of a struct a method declares in its own module; null for another module's.</summary>
    private ObjectLayout? StructLayout(RecordedType declared)
    {
        if (declared.Type.Kind != HandleKind.TypeDefinition)
        {
            return null;
        }
        foreach (ModuleInfo module in _modules.Values)
        {
            // The declaring module is the one whose metadata names the type by this handle and name.
            MetadataReader reader = module.MetadataReader.PeMetadataReader;
            TypeDefinitionHandle handle = (TypeDefinitionHandle)declared.Type;
            if (!module.IsUserCode || MetadataTokens.GetRowNumber(handle) > reader.GetTableRowCount(TableIndex.TypeDef)
                || !MetadataTypeNames.Of(reader, handle).EndsWith(declared.Name, StringComparison.Ordinal))
            {
                continue;
            }
            if (module.Module.TryGetClassFromToken(new mdTypeDef((uint)MetadataTokens.GetToken(handle)), out ICorDebugClass type) is Cor.S_OK && type is ICorDebugClass2 generic
                && generic.TryGetParameterizedType(CorElementType.VALUETYPE, 0, [], out ICorDebugType exact) is Cor.S_OK && exact is ICorDebugType2 typed
                && typed.TryGetTypeID(out COR_TYPEID id) is Cor.S_OK)
            {
                return LayoutOf(id.token1);
            }
        }
        return null;
    }

    /// <summary>A type by its method table's address, read once: its name, its kind, its fields and its bases'.</summary>
    private ObjectLayout? LayoutOf(ulong table)
    {
        if (table == 0)
        {
            return null;
        }
        if (_layouts.TryGetValue(table, out ObjectLayout? known))
        {
            return known;
        }
        ObjectLayout? layout = null;
        if (_process is ICorDebugProcess5 heap && heap.TryGetTypeForTypeID(new COR_TYPEID { token1 = table }, out ICorDebugType? type) is Cor.S_OK && type is not null
            && type.TryGetType(out CorElementType element) is Cor.S_OK)
        {
            // The runtime's own layout tells a string, which a type read by its table names a class, and where a box holds a value.
            bool own = heap.TryGetTypeLayout(new COR_TYPEID { token1 = table }, out COR_TYPE_LAYOUT laidOut) is Cor.S_OK;
            if (own && laidOut.type is CorElementType.STRING)
            {
                element = CorElementType.STRING;
            }
            string name = GetCorDebugTypeFriendlyName(type);
            if (element is CorElementType.SZARRAY or CorElementType.ARRAY)
            {
                CorElementType of = type.TryGetFirstTypeParameter(out ICorDebugType item) is Cor.S_OK && item.TryGetType(out CorElementType kind) is Cor.S_OK ? kind : CorElementType.END;
                layout = new ObjectLayout(name, element, [], of, PrimitiveSize(of) ?? 0);
            }
            else
            {
                List<RecordedField> fields = [];
                COR_TYPEID id = new() { token1 = table };
                for (int level = 0; level < 16 && id.token1 != 0; level++)
                {
                    fields.InsertRange(0, OwnFields(heap, id));
                    if (heap.TryGetTypeLayout(id, out COR_TYPE_LAYOUT laid) is not Cor.S_OK)
                    {
                        break;
                    }
                    id = laid.parentID;
                }
                bool value = element is not (CorElementType.CLASS or CorElementType.STRING or CorElementType.OBJECT);
                layout = new ObjectLayout(name, element, fields, Printed: element == CorElementType.CLASS ? PrintedFields(type, fields) : null)
                {
                    Boxed = value && own && laidOut.boxOffset > 0 ? (int)laidOut.boxOffset : null,
                    Enum = value && fields is [{ Declared: "value__" }] ? EnumOf(type) : null,
                };
            }
        }
        _layouts[table] = layout;
        return layout;
    }

    /// <summary>The metadata an enum's members' names are read from, its module's and its token; null where it is not read.</summary>
    private static (IMetaDataImport Metadata, mdTypeDef Token)? EnumOf(ICorDebugType type)
    {
        try
        {
            return type.TryGetClass(out ICorDebugClass owner) is Cor.S_OK ? (owner.Module.GetMetaDataInterface<IMetaDataImport>(), owner.Token) : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }

    /// <summary>A record's printing's members (<see cref="PrintedMembers"/>) among its fields, none for one no field holds;
    /// null for no record.</summary>
    private static IReadOnlyList<(string Name, RecordedField? Field)>? PrintedFields(ICorDebugType type, List<RecordedField> fields)
    {
        try
        {
            if (PrintedMembers(type) is not { } printed)
            {
                return null;
            }
            List<(string Name, RecordedField? Field)> found = [];
            foreach ((ICorDebugClass _, mdFieldDef field, string name) in printed)
            {
                found.Add((name, field.IsNil ? null : fields.LastOrDefault(each => each.Token == field.Value)));
            }
            return found;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }

    /// <summary>A type's own instance fields, by the names the person wrote: an auto-property's by the property's name, the
    /// compiler's others kept by their declared names but shown in no row.</summary>
    private IEnumerable<RecordedField> OwnFields(ICorDebugProcess5 heap, COR_TYPEID id)
    {
        if (heap.TryGetTypeFields(id, 0, null, out uint count) < 0 || count == 0 || heap.TryGetTypeForTypeID(id, out ICorDebugType? type) is not Cor.S_OK || type is null
            || type.TryGetClass(out ICorDebugClass owner) is not Cor.S_OK || FindModule(owner.Module) is not { } module)
        {
            return [];
        }
        COR_FIELD[] fields = new COR_FIELD[count];
        if (heap.TryGetTypeFields(id, count, fields, out uint read) < 0)
        {
            return [];
        }
        MetadataReader reader = module.MetadataReader.PeMetadataReader;
        List<RecordedField> named = [];
        foreach (COR_FIELD field in fields.AsSpan(0, (int)Math.Min(read, count)))
        {
            if ((field.token & 0xFF00_0000) != 0x0400_0000 || (field.token & 0x00FF_FFFF) > reader.GetTableRowCount(TableIndex.Field))
            {
                continue;
            }
            string declared = reader.GetString(reader.GetFieldDefinition(MetadataTokens.FieldDefinitionHandle(field.token & 0x00FF_FFFF)).Name);
            int backing = declared.StartsWith('<') ? declared.IndexOf(">k__BackingField", StringComparison.Ordinal) : -1;
            string name = backing > 0 ? declared[1..backing] : declared;
            named.Add(new RecordedField(name, field.offset, field.fieldType, field.id, !declared.StartsWith('<') || backing > 0, declared, (uint)field.token));
        }
        return named;
    }

    /// <summary>The bytes of a primitive of an element type, null for another kind.</summary>
    private static int? PrimitiveSize(CorElementType element) => element switch
    {
        CorElementType.BOOLEAN or CorElementType.I1 or CorElementType.U1 => 1,
        CorElementType.CHAR or CorElementType.I2 or CorElementType.U2 => 2,
        CorElementType.I4 or CorElementType.U4 or CorElementType.R4 => 4,
        CorElementType.I8 or CorElementType.U8 or CorElementType.R8 or CorElementType.I or CorElementType.U => 8,
        _ => null,
    };
}
