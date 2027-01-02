using System.Buffers.Binary;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.PresentationHintModels;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>A recorded call's values read from the bytes the recorder copied, by the types the method declares (whichever
/// module defines them) and, for an object, the type its bytes name, laid out as the runtime lays it (ICorDebugProcess5):
/// each value as it was, written as Variables writes it live with no code run (<see cref="PrimitiveText"/>,
/// <see cref="DecimalText"/>, <see cref="PrintedPrimitive"/>), its members below as they were; a member's object, which
/// the recorder did not copy, read as it is at the stop where no garbage collection has run since, which may have moved
/// it, and said not read otherwise. None of the program's code runs.</summary>
public partial class ManagedDebugger
{
    /// <summary>A type as recorded values read it: its name, kind, own and base fields (each its name, offset, kind and type),
    /// for an array its elements' kind and size and where its first lies, as the runtime lays it out, and for a record its
    /// printing's members (<see cref="PrintedMembers"/>).</summary>
    private sealed record ObjectLayout(string Name, CorElementType Element, IReadOnlyList<RecordedField> Fields, CorElementType ElementOf = CorElementType.END, int ElementSize = 0,
        IReadOnlyList<(string Name, RecordedField? Field)>? Printed = null, int FirstElement = 0)
    {
        /// <summary>For a value type, where its value lies in a box of it, past the box's type pointer; null for a reference
        /// type. Its fields' offsets are from the value's start.</summary>
        public int? Boxed { get; init; }

        /// <summary>For an enum, the metadata its members' names are read from, by which its value is shown.</summary>
        public (IMetaDataImport Metadata, mdTypeDef Token)? Enum { get; init; }

        /// <summary>For an array of a value type (an enum, a struct), its elements' layout, by which each is shown.</summary>
        public ObjectLayout? Items { get; init; }

        /// <summary>For an array of more dimensions, how many it has and where their lengths lie, each's lowest index after
        /// them; 0 for a one-dimensional array, whose length alone says its bounds.</summary>
        public int Ranks { get; init; }

        /// <inheritdoc cref="Ranks"/>
        public int RankOffset { get; init; }
    }

    /// <summary>A field: the name a row shows (an auto-property's by the property's), its offset, kind and type, whether a
    /// row shows it (none of the compiler's own), its name as declared, its token and whether it
    /// is readonly.</summary>
    private sealed record RecordedField(string Name, uint Offset, CorElementType Kind, COR_TYPEID Type, bool Shown = true, string? Declared = null, uint Token = 0, bool Fixed = false);

    /// <summary>A type's field by the name it is declared by; null for none.</summary>
    private static RecordedField? FieldNamed(ObjectLayout layout, string declared) => layout.Fields.LastOrDefault(field => (field.Declared ?? field.Name) == declared);

    /// <summary>A type's field by the first of the names given that it declares one by; null for none.</summary>
    private static RecordedField? FieldNamed(ObjectLayout layout, string[] declared) => declared.Select(name => FieldNamed(layout, name)).FirstOrDefault(field => field is not null);

    /// <summary>Each type read, by its method table's address.</summary>
    private readonly Dictionary<ulong, ObjectLayout?> _layouts = [];

    /// <summary>Rows of a call's values named <paramref name="names"/>, declared in <paramref name="module"/> as
    /// <paramref name="types"/>, from the recorded <paramref name="values"/>, one past them said not kept where
    /// <paramref name="whole"/>; a member's object read at the stop only where <paramref name="fresh"/>.</summary>
    private List<VariableInfo> RecordedRows(Capture capture, ModuleInfo module, IReadOnlyList<string> names, IReadOnlyList<RecordedType> types, IReadOnlyList<RingValue> values,
        bool fresh, bool whole = false)
    {
        List<VariableInfo> rows = [];
        for (int i = 0; i < names.Count && (whole || i < values.Count); i++)
        {
            RecordedType declared = i < types.Count ? types[i] : RecordedType.None;
            rows.Add(i < values.Count ? RecordedRow(capture, names[i], declared, values[i], fresh, module) : NotRead(names[i], declared.Name, DebuggerWords.RecordedNotCopied));
        }
        capture.Count += rows.Count;
        return rows;
    }

    /// <summary>A recorded value's row, by the type it is declared as in <paramref name="module"/> (none for a type no module
    /// is needed to read, an object's, which its bytes name).</summary>
    private VariableInfo RecordedRow(Capture capture, string name, RecordedType declared, RingValue value, bool fresh, ModuleInfo? module = null)
    {
        try
        {
            return value.Kind switch
            {
                RecorderLayout.ValueKind.Object => ObjectRow(capture, name, declared, value, fresh),
                RecorderLayout.ValueKind.Pointee or RecorderLayout.ValueKind.ThisValue when (value.Flags & RecorderLayout.ValueFlags.Unread) != 0 =>
                    NotRead(name, declared.Name, DebuggerWords.RecordedUnreadable),
                RecorderLayout.ValueKind.Pointee when declared.Pointee is { } pointee && value.Bytes.Length > 0 => BytesRow(capture, module, name, pointee, value.Bytes, fresh),
                RecorderLayout.ValueKind.ThisValue => StructRow(capture, module, name, declared with { Element = CorElementType.VALUETYPE }, value.Bytes, fresh),
                RecorderLayout.ValueKind.Bytes => BytesRow(capture, module, name, declared, value.Bytes, fresh),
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
    private VariableInfo BytesRow(Capture capture, ModuleInfo? module, string name, RecordedType declared, byte[] bytes, bool fresh)
    {
        if (PrimitiveSize(declared.Element) is int size && bytes.Length >= size)
        {
            return Row(name, PrimitiveText(declared.Element, bytes.AsSpan(0, size)), declared.Name);
        }
        if (declared.Element == CorElementType.VALUETYPE)
        {
            return StructRow(capture, module, name, declared, bytes, fresh);
        }
        // A reference copied as its bytes alone (a runtime-async method's), or a type parameter's that may be one.
        if (bytes.Length == 8 && BinaryPrimitives.ReadUInt64LittleEndian(bytes) is var address)
        {
            if (declared.Element is CorElementType.CLASS or CorElementType.STRING or CorElementType.OBJECT or CorElementType.SZARRAY or CorElementType.ARRAY or CorElementType.GENERICINST)
            {
                return ReferenceAtStop(capture, name, declared.Name, address, fresh);
            }
            if (declared.Element is CorElementType.VAR or CorElementType.MVAR && fresh && ObjectAtStop(capture, name, address) is { } held)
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

    /// <summary>A struct's value from its bytes, by the type the runtime made of its declaration in <paramref name="module"/>
    /// (<see cref="DeclaredLayout"/>), as <see cref="ValueRow"/> reads it; by its declared type's name where none is made.</summary>
    private VariableInfo StructRow(Capture capture, ModuleInfo? module, string name, RecordedType declared, byte[] bytes, bool fresh) =>
        module is not null && DeclaredLayout(module, declared) is { } layout ? ValueRow(capture, name, layout, bytes, fresh) : Row(name, TypeAlone(declared.Name), declared.Name);

    /// <summary>A value type's value from its own bytes (a box's past its type pointer, a field's from its offset), as Variables
    /// shows it with no code run: a nullable as its value under its own type's name, or null; a primitive's, a decimal's or an
    /// enum's text (<see cref="ValueText"/>); else a tuple's or a record's text (<see cref="Composed"/>), or its type's name
    /// in braces, opening to its members as they were.</summary>
    private VariableInfo ValueRow(Capture capture, string name, ObjectLayout layout, byte[] bytes, bool fresh)
    {
        if (NullableOf(layout) is ({ } has, { } held))
        {
            if (has.Offset >= bytes.Length || bytes[(int)has.Offset] == 0)
            {
                return has.Offset >= bytes.Length ? NotRead(name, layout.Name, DebuggerWords.RecordedNotCopied) : Row(name, "null", layout.Name);
            }
            VariableInfo value = held.Kind == CorElementType.VALUETYPE && LayoutOf(held.Type.token1) is { } inner
                ? ValueRow(capture, name, inner, bytes[(int)held.Offset..], fresh)
                : FieldRow(capture, name, held, bytes, fresh);
            value.Type = layout.Name;
            return value;
        }
        return ValueText(layout, bytes) is { } text ? Row(name, text, layout.Name)
            : Row(name, Composed(capture, layout, bytes, fresh, 0) ?? TypeAlone(layout.Name), layout.Name, MembersOf(capture, layout, bytes, fresh));
    }

    /// <summary>A nullable's fields, whether it has a value and the value; null for any other type.</summary>
    private static (RecordedField Has, RecordedField Value)? NullableOf(ObjectLayout layout) =>
        layout.Name.EndsWith('?') && layout.Fields.Count == 2 && FieldNamed(layout, "hasValue") is { Kind: CorElementType.BOOLEAN } has && FieldNamed(layout, "value") is { } held
            ? (has, held)
            : null;

    /// <summary>The text of a value type's value from its own bytes, as a row shows it: a primitive's (one boxed is a struct
    /// of its one field), a decimal's digits, an enum's names; null for any other struct, or one not copied whole.</summary>
    private string? ValueText(ObjectLayout layout, byte[] bytes)
    {
        if (layout.Name == "decimal")
        {
            return DecimalText(bytes);
        }
        bool primitive = PrimitiveTypes.OfKeyword(layout.Name) is { IsPrimitiveValue: true };
        // A primitive's one field is its value, an enum's its underlying number.
        if (layout.Fields is [{ } only] && (primitive || only.Declared == "value__"))
        {
            string? number = PrimitiveFieldText(only, bytes, (int)only.Offset);
            return number is not null && layout.Enum is { } named ? GetEnumDisplayValue(named.Metadata, named.Token, number) : number;
        }
        return primitive && PrimitiveSize(layout.Element) is int width && width <= bytes.Length ? PrimitiveText(layout.Element, bytes.AsSpan(0, width)) : null;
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

    /// <summary>The text of a value whose type composes it of its members, from its bytes, as Variables shows it with no code
    /// run: a tuple's members in brackets ("(2, "x")", a tuple of eight or more flattened as its Rest), a record's as its
    /// printing writes them (<see cref="RecordPrinted"/>); null for any other type.</summary>
    private string? Composed(Capture capture, ObjectLayout layout, byte[] bytes, bool fresh, int nesting)
    {
        if (!IsTupleType(layout.Name))
        {
            return RecordPrinted(capture, layout, bytes, fresh, nesting);
        }
        string prefix = layout.Element == CorElementType.CLASS ? "m_" : string.Empty;
        List<string> members = [];
        for (int i = 1; i <= 7 && FieldNamed(layout, string.Create(CultureInfo.InvariantCulture, $"{prefix}Item{i}")) is { } item; i++)
        {
            members.Add(FieldText(capture, item, bytes, fresh, nesting));
        }
        if (FieldNamed(layout, $"{prefix}Rest") is { } rest)
        {
            string text = FieldText(capture, rest, bytes, fresh, nesting);
            members.Add(rest.Kind == CorElementType.VALUETYPE && text.Length > 1 && text[0] == '(' && text[^1] == ')' ? text[1..^1] : text);
        }
        return $"({string.Join(", ", members)})";
    }

    /// <summary>A record's text from its bytes as its printing writes it ("Order { Id = O-1, Quantity = 2 }"), each member as
    /// <see cref="PrintedOf"/> writes it, one whose text only code gives, or not read, as <see cref="Unprinted"/>; null for a
    /// value of no record.</summary>
    private string? RecordPrinted(Capture capture, ObjectLayout layout, byte[] bytes, bool fresh, int nesting)
    {
        if (layout.Printed is not { } printed)
        {
            return null;
        }
        List<string> members = [];
        foreach ((string name, RecordedField? field) in printed)
        {
            members.Add($"{name} = {(field is null ? null : PrintedOf(capture, field, bytes, fresh, nesting)) ?? Unprinted}");
        }
        return RecordText(layout.Name, members);
    }

    /// <summary>A record's member as its printing writes it, by its ToString, from the record's bytes, as a live one's is
    /// (<see cref="PrintedAsync"/>): a primitive, a decimal and an enum's names as <see cref="PrintedPrimitive"/> writes them
    /// (numbers as <see cref="Capture.Numbers"/> writes them), a nullable's value or nothing, a record of its own, a string or
    /// a record it refers to read at the stop where <paramref name="fresh"/>; null for a kind whose text only code gives, or
    /// one not copied or not read.</summary>
    private string? PrintedOf(Capture capture, RecordedField field, byte[] bytes, bool fresh, int nesting)
    {
        int at = (int)field.Offset;
        if (PrimitiveSize(field.Kind) is int size)
        {
            if (at + size > bytes.Length)
            {
                return null;
            }
            return field.Type.token1 != 0 && LayoutOf(field.Type.token1) is { Enum: not null } && PrimitiveFieldText(field, bytes, at) is { } named
                ? PrintedEnum(named)
                : PrintedPrimitive(field.Kind, bytes.AsSpan(at, size), capture.Numbers);
        }
        if (field.Kind == CorElementType.VALUETYPE)
        {
            return at < bytes.Length && LayoutOf(field.Type.token1) is { } inner ? PrintedValue(capture, inner, bytes[at..], fresh, nesting) : null;
        }
        if (!IsReference(field.Kind) || at + 8 > bytes.Length)
        {
            return null;
        }
        ulong address = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(at));
        if (address == 0)
        {
            return string.Empty;
        }
        if (!fresh || _process is not ICorDebugProcess5 heap || TableAt(address) is not { } layout)
        {
            return null;
        }
        if (layout.Element == CorElementType.STRING)
        {
            return TextAt(heap, address);
        }
        byte[] held = Read(heap, address, ExceptionBytes);
        return layout.Boxed is int boxed ? held.Length > boxed ? PrintedValue(capture, layout, held[boxed..], fresh, nesting) : null
            : nesting + 1 < DisplayNesting ? RecordPrinted(capture, layout, held, fresh, nesting + 1) : null;
    }

    /// <summary>A value type's value as a record's printing writes it, from its own bytes: a decimal, an enum's names and a
    /// primitive as <see cref="PrintedPrimitive"/> writes them, a nullable's value or nothing, a record of its own; null for
    /// another struct, whose ToString only its code gives.</summary>
    private string? PrintedValue(Capture capture, ObjectLayout layout, byte[] own, bool fresh, int nesting)
    {
        if (layout.Name == "decimal")
        {
            return PrintedDecimal(own, capture.Numbers);
        }
        if (layout.Enum is not null)
        {
            return ValueText(layout, own) is { } shown ? PrintedEnum(shown) : null;
        }
        if (PrimitiveTypes.OfKeyword(layout.Name) is { IsPrimitiveValue: true, Code: { } code })
        {
            return PrintedPrimitive(MetadataTypeNames.ElementTypeOf(code), own, capture.Numbers);
        }
        if (NullableOf(layout) is ({ } has, { } value))
        {
            return has.Offset >= own.Length ? null : own[(int)has.Offset] == 0 ? string.Empty : PrintedOf(capture, value, own, fresh, nesting);
        }
        return nesting + 1 < DisplayNesting ? RecordPrinted(capture, layout, own, fresh, nesting + 1) : null;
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
            return Row(name, TypeAlone(declared.Name), declared.Name);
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
            return Row(name, ArrayText(layout, value.Bytes), layout.Name, Bounds(layout, value.Bytes) is { } bounds && bounds.Lengths.All(length => length > 0)
                ? ElementsOf(capture, layout, value.Bytes, bounds, fresh) : 0);
        }
        return Row(name, Composed(capture, layout, value.Bytes, fresh, 0) ?? TypeAlone(layout.Name), layout.Name, MembersOf(capture, layout, value.Bytes, fresh));
    }

    /// <summary>An array's text from its first bytes, as Variables shows it (<see cref="ArrayShown"/>): its element type and
    /// each dimension's length ("int[3]", "int[2, 3]"); its type in braces where its bounds were not copied.</summary>
    private static string ArrayText(ObjectLayout layout, byte[] bytes) =>
        Bounds(layout, bytes) is { } bounds ? ArrayShown(layout.Name, [.. bounds.Lengths.Select(length => (uint)length)]) : TypeAlone(layout.Name);

    /// <summary>An array's bounds from its bytes: each dimension's length and lowest index, a one-dimensional array's its
    /// length from 0; null where they were not copied, or one of more dimensions not laid out.</summary>
    private static (int[] Lengths, int[] Lowest)? Bounds(ObjectLayout layout, byte[] bytes)
    {
        if (layout.Element == CorElementType.SZARRAY)
        {
            return bytes.Length >= 12 ? ([BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8))], [0]) : null;
        }
        if (layout.Ranks == 0 || layout.RankOffset + 8 * layout.Ranks > bytes.Length)
        {
            return null;
        }
        int[] lengths = [.. Enumerable.Range(0, layout.Ranks).Select(rank => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(layout.RankOffset + 4 * rank)))];
        int[] lowest = [.. Enumerable.Range(0, layout.Ranks).Select(rank => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(layout.RankOffset + 4 * (layout.Ranks + rank))))];
        return (lengths, lowest);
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
        List<VariableInfo> rows = [.. layout.Fields.Where(field => field.Shown).Select(field => FieldRow(capture, field.Name, field, bytes, fresh))];
        capture.Count += rows.Count;
        return rows.Count == 0 ? 0 : capture.Add(rows);
    }

    /// <summary>One field's row, named <paramref name="name"/>, from an object's bytes: a primitive's text, a reference read at
    /// the stop where <paramref name="fresh"/>, a struct as <see cref="ValueRow"/> reads it, opening to its own members.</summary>
    private VariableInfo FieldRow(Capture capture, string name, RecordedField field, byte[] bytes, bool fresh)
    {
        if (PrimitiveSize(field.Kind is CorElementType.PTR ? CorElementType.I : field.Kind) is not null)
        {
            return PrimitiveFieldText(field, bytes, (int)field.Offset) is { } number ? Row(name, number, FieldTypeName(field)) : NotRead(name, FieldTypeName(field), DebuggerWords.RecordedNotCopied);
        }
        if (IsReference(field.Kind))
        {
            return field.Offset + 8 <= bytes.Length ? ReferenceAtStop(capture, name, FieldTypeName(field), BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan((int)field.Offset)), fresh)
                : NotRead(name, FieldTypeName(field), DebuggerWords.RecordedNotCopied);
        }
        if (field.Kind == CorElementType.VALUETYPE && LayoutOf(field.Type.token1) is { } held)
        {
            return field.Offset < bytes.Length ? ValueRow(capture, name, held, bytes[(int)field.Offset..], fresh) : NotRead(name, held.Name, DebuggerWords.RecordedNotCopied);
        }
        return Row(name, TypeAlone(FieldTypeName(field)), FieldTypeName(field));
    }

    /// <summary>One field's text from an object's bytes, as its row (<see cref="FieldRow"/>) shows it, for a value composed of
    /// its members; <see cref="Unprinted"/> for one not copied.</summary>
    private string FieldText(Capture capture, RecordedField field, byte[] bytes, bool fresh, int nesting)
    {
        int at = (int)field.Offset;
        if (PrimitiveSize(field.Kind is CorElementType.PTR ? CorElementType.I : field.Kind) is not null)
        {
            return PrimitiveFieldText(field, bytes, at) ?? Unprinted;
        }
        if (IsReference(field.Kind))
        {
            return at + 8 <= bytes.Length ? ReferenceAtStop(capture, field.Name, FieldTypeName(field), BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(at)), fresh, nesting + 1).Value : Unprinted;
        }
        if (field.Kind == CorElementType.VALUETYPE && LayoutOf(field.Type.token1) is { } held && at < bytes.Length)
        {
            byte[] own = bytes[at..];
            if (NullableOf(held) is ({ } has, { } value))
            {
                return has.Offset >= own.Length ? Unprinted : own[(int)has.Offset] == 0 ? "null" : FieldText(capture, value, own, fresh, nesting);
            }
            return ValueText(held, own) ?? (nesting + 1 < DisplayNesting ? Composed(capture, held, own, fresh, nesting + 1) : null) ?? TypeAlone(held.Name);
        }
        return TypeAlone(FieldTypeName(field));
    }

    /// <summary>An array's element type's name, as its type's name writes it ("string" of "string[]" and "string[,]", "int[]"
    /// of "int[][]").</summary>
    private static string ElementTypeName(ObjectLayout array)
    {
        (string element, string rest) = ArrayParts(array.Name);
        return element + rest;
    }

    /// <summary>Whether a value of an element type is a reference to an object.</summary>
    private static bool IsReference(CorElementType kind) =>
        kind is CorElementType.CLASS or CorElementType.STRING or CorElementType.OBJECT or CorElementType.SZARRAY or CorElementType.ARRAY or CorElementType.GENERICINST;

    /// <summary>An array's first elements from its bytes, as many as were copied, each as Variables shows it: a primitive's
    /// text, a value type's as <see cref="ValueRow"/> reads it (opening to a struct's members), a reference's object read at
    /// the stop where <paramref name="fresh"/>; one of more dimensions listed as Variables lists a live one, each index of an
    /// outer dimension a row ("[1, ...]") opening to the next dimension's, the last's elements ("[1, 2]") under them.</summary>
    private int ElementsOf(Capture capture, ObjectLayout layout, byte[] bytes, (int[] Lengths, int[] Lowest) bounds, bool fresh)
    {
        int listed = 0;
        int reference = Dimension([], 0);
        if (listed < bounds.Lengths.Aggregate(1L, (count, length) => count * length))
        {
            capture.Cut(DebuggerWords.RecordedNotCopied);
        }
        return reference;

        // The rows of the dimension after the indices given, its first element the array's flat element at that place.
        int Dimension(int[] indices, long first)
        {
            int dimension = indices.Length;
            bool outer = dimension < bounds.Lengths.Length - 1;
            long stride = bounds.Lengths.Skip(dimension + 1).Aggregate(1L, (count, length) => count * length);
            List<VariableInfo> rows = [];
            for (int i = 0; i < bounds.Lengths[dimension] && listed < RecordedValues; i++)
            {
                int[] at = [.. indices, bounds.Lowest[dimension] + i];
                string name = $"[{string.Join(", ", at.Select(index => index.ToString(CultureInfo.InvariantCulture)))}{(outer ? ", ..." : string.Empty)}]";
                if (outer)
                {
                    int inner = Dimension(at, first + i * stride);
                    if (inner == 0)
                    {
                        break;
                    }
                    rows.Add(new VariableInfo { Name = name, Value = string.Empty, Type = string.Empty, VariablesReference = inner, PresentationHint = new VariablePresentationHint { Kind = PresentationHintKind.Virtual } });
                    continue;
                }
                if (Element(name, first + i) is not { } element)
                {
                    break;
                }
                rows.Add(element);
                listed++;
            }
            capture.Count += rows.Count;
            return rows.Count == 0 ? 0 : capture.Add(rows);
        }

        // The array's flat element at a place, where it was copied whole.
        VariableInfo? Element(string name, long index)
        {
            int size = layout.ElementSize;
            long start = layout.FirstElement + index * size;
            if (size <= 0 || start + size > bytes.Length)
            {
                return null;
            }
            byte[] element = bytes[(int)start..(int)(start + size)];
            return layout.Items is { } items ? ValueRow(capture, name, items, element, fresh)
                : IsReference(layout.ElementOf) ? ReferenceAtStop(capture, name, ElementTypeName(layout), size == 8 ? BinaryPrimitives.ReadUInt64LittleEndian(element) : 0, fresh)
                : PrimitiveSize(layout.ElementOf) is not null ? Row(name, PrimitiveText(layout.ElementOf, element), MetadataTypeNames.PrimitiveOf(layout.ElementOf)?.Keyword)
                : NotRead(name, ElementTypeName(layout), DebuggerWords.RecordedNotCopied);
        }
    }

    /// <summary>A member's object, read at the stop where no garbage collection ran since it was recorded, as its row shows
    /// it (<see cref="ObjectAtStop"/>); said not read otherwise.</summary>
    private VariableInfo ReferenceAtStop(Capture capture, string name, string type, ulong address, bool fresh, int nesting = 0) =>
        address == 0 ? Row(name, "null", type)
        : (fresh ? ObjectAtStop(capture, name, address, nesting) : null) ?? NotRead(name, type, fresh ? DebuggerWords.RecordedTypeUnknown : DebuggerWords.RecordedMovedSince);

    /// <summary>The object at an address as it is at the stop, its text as a row shows it, opening to nothing: a string's, a
    /// boxed value's as the value's, a tuple's or a record's (<see cref="Composed"/>), another object's type in braces; null
    /// where no object of a type of the runtime's lies there (<see cref="TableAt"/>).</summary>
    private VariableInfo? ObjectAtStop(Capture capture, string name, ulong address, int nesting = 0)
    {
        if (address == 0 || _process is not ICorDebugProcess5 heap || TableAt(address) is not { } layout)
        {
            return null;
        }
        if (layout.Element == CorElementType.STRING)
        {
            return Row(name, SymbolDisplay.FormatLiteral(TextAt(heap, address) ?? string.Empty, quote: true), "string");
        }
        string? text = null;
        if (nesting < DisplayNesting)
        {
            byte[] bytes = Read(heap, address, ExceptionBytes);
            text = layout.Boxed is int boxed ? bytes.Length > boxed ? ValueText(layout, bytes[boxed..]) ?? Composed(capture, layout, bytes[boxed..], true, nesting + 1) : null
                : layout.Element is CorElementType.SZARRAY or CorElementType.ARRAY ? ArrayText(layout, bytes)
                : Composed(capture, layout, bytes, true, nesting + 1);
        }
        return Row(name, text ?? TypeAlone(layout.Name), layout.Name);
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

    /// <summary>The layout of the type the runtime made of a value type a method of <paramref name="module"/> declares
    /// (<see cref="RuntimeTypeOf"/>), read once for each declaration; null for one it has not made.</summary>
    private ObjectLayout? DeclaredLayout(ModuleInfo module, RecordedType declared)
    {
        if (_declaredLayouts.TryGetValue((module, declared), out ObjectLayout? known))
        {
            return known;
        }
        ObjectLayout? layout = null;
        try
        {
            layout = RuntimeTypeOf(module, declared) is { } type && IdOf(type) is ulong table ? LayoutOf(table) : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"The type {declared.Name} a recorded method declares was not found: {error.Message}");
        }
        _declaredLayouts[(module, declared)] = layout;
        return layout;
    }

    /// <summary>Each declared value type's layout read, by the module declaring it and its declaration, forgotten with every
    /// table as a module unloads.</summary>
    private readonly Dictionary<(ModuleInfo Module, RecordedType Declared), ObjectLayout?> _declaredLayouts = [];

    /// <summary>The runtime's type of a type a method of <paramref name="module"/> declares, made with its type arguments: a
    /// primitive's of CoreLib, one the module defines, or one it refers to, found where <see cref="Defining"/> finds it; null
    /// for a type parameter, an array, or a type no module loaded defines.</summary>
    private ICorDebugType? RuntimeTypeOf(ModuleInfo module, RecordedType declared)
    {
        if (MetadataTypeNames.PrimitiveOf(declared.Element) is { } primitive)
        {
            return CoreLib is { } coreLib ? TypeNamed(coreLib.Module, primitive.SystemName, [], primitive.Type.IsValueType ? CorElementType.VALUETYPE : CorElementType.CLASS) : null;
        }
        (ModuleInfo Module, mdTypeDef Token)? definition = declared.Element is not (CorElementType.VALUETYPE or CorElementType.CLASS) ? null : declared.Type.Kind switch
        {
            HandleKind.TypeDefinition => (module, new mdTypeDef((uint)MetadataTokens.GetToken(declared.Type))),
            HandleKind.TypeReference => Defining(module, (TypeReferenceHandle)declared.Type),
            _ => null,
        };
        if (definition is not { } found || found.Module.Module.TryGetClassFromToken(found.Token, out ICorDebugClass type) is not Cor.S_OK || type is not ICorDebugClass2 generic)
        {
            return null;
        }
        List<ICorDebugType> arguments = [];
        foreach (RecordedType argument in declared.Arguments ?? [])
        {
            if (RuntimeTypeOf(module, argument) is not { } made)
            {
                return null;
            }
            arguments.Add(made);
        }
        return generic.TryGetParameterizedType(declared.Element, (uint)arguments.Count, [.. arguments], out ICorDebugType exact) is Cor.S_OK ? exact : null;
    }

    /// <summary>The module defining a type <paramref name="module"/> refers to and its token there: looked for in the
    /// assembly the reference names (the module itself for its own), then CoreLib, then each other module loaded, as a
    /// reference assembly forwards its types; null where none defines it.</summary>
    private (ModuleInfo Module, mdTypeDef Token)? Defining(ModuleInfo module, TypeReferenceHandle handle)
    {
        MetadataReader reader = module.MetadataReader.PeMetadataReader;
        EntityHandle scope = reader.GetTypeReference(handle).ResolutionScope;
        while (scope.Kind == HandleKind.TypeReference)
        {
            scope = reader.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        }
        string? assembly = scope.Kind == HandleKind.AssemblyReference ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) : null;
        string name = MetadataTypeNames.Of(reader, handle);
        ModuleInfo? coreLib = CoreLib;
        foreach (ModuleInfo candidate in _modules.Values.OrderBy(each =>
            (assembly is null ? ReferenceEquals(each, module) : string.Equals(AssemblyNameOf(each), assembly, StringComparison.OrdinalIgnoreCase)) ? 0 : ReferenceEquals(each, coreLib) ? 1 : 2))
        {
            if (candidate.Module.GetMetaDataInterface<IMetaDataImport>().FindMaybeNestedTypeDefByNameOrNull(name) is { } token)
            {
                return (candidate, token);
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
                // Where an array's elements lie and their size, as the runtime lays them out, and one of more dimensions its bounds.
                bool arrayLaid = heap.TryGetArrayLayout(new COR_TYPEID { token1 = table }, out COR_ARRAY_LAYOUT array) is Cor.S_OK
                    && (element == CorElementType.SZARRAY ? array.numRanks == 1 : array.numRanks >= 1 && array.rankSize == 4);
                // A struct's elements by the table the layout names: .NET 9 asked an element type's own (a dictionary's Entry) ends the debugger.
                ObjectLayout? items = arrayLaid && of == CorElementType.VALUETYPE ? LayoutOf(array.componentID.token1) : null;
                arrayLaid &= of != CorElementType.VALUETYPE || items is not null;
                layout = arrayLaid
                    ? new ObjectLayout(name, element, [], of, (int)array.elementSize, FirstElement: (int)array.firstElementOffset)
                    {
                        Items = items,
                        Ranks = element == CorElementType.ARRAY ? (int)array.numRanks : 0,
                        RankOffset = element == CorElementType.ARRAY ? (int)array.rankOffset : 0,
                    }
                    : new ObjectLayout(name, element, [], of);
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
                layout = new ObjectLayout(name, element, fields, Printed: element is CorElementType.CLASS or CorElementType.VALUETYPE ? PrintedFields(type, fields) : null)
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
            FieldDefinition definition = reader.GetFieldDefinition(MetadataTokens.FieldDefinitionHandle(field.token & 0x00FF_FFFF));
            string declared = reader.GetString(definition.Name);
            string? property = PropertyOf(reader, definition, declared);
            named.Add(new RecordedField(property ?? declared, field.offset, field.fieldType, field.id, property is not null || !declared.StartsWith('<') && MadeName.Of(declared).Kind is MadeKind.None,
                declared, (uint)field.token, definition.Attributes.HasFlag(System.Reflection.FieldAttributes.InitOnly)));
        }
        return named;
    }

    /// <summary>The property a compiler made a field for: C#'s by the field's name, Visual Basic's (<c>_Total</c>) by the
    /// property of the name after its first sign; null for a field written as one.</summary>
    private static string? PropertyOf(MetadataReader reader, FieldDefinition field, string declared)
    {
        if (declared.StartsWith('<') && declared.IndexOf(">k__BackingField", StringComparison.Ordinal) is > 0 and int end)
        {
            return declared[1..end];
        }
        return declared.StartsWith('_') && ModuleMetadataReader.HasAttribute(reader, field.GetCustomAttributes(), ModuleMetadataReader.CompilerGenerated)
            && reader.GetTypeDefinition(field.GetDeclaringType()).GetProperties().Any(property => reader.StringComparer.Equals(reader.GetPropertyDefinition(property).Name, declared[1..]))
            ? declared[1..] : null;
    }
}
