using System.Buffers.Binary;
using System.Globalization;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>A method table read from a recording or from the program's memory reaches the runtime's reading of types only
/// once the debugger's own reads, which fail safely where memory is gone, find in it the runtime's own invariant: its class
/// pointing back to it, or for an instantiation, its canonical table's class pointing back to that table. The runtime's
/// debugging library reads a table it is given as one, and a table that is none (an unloaded type's, a word that never was
/// a type's) ends the debugger there. Where a table lies in a table and in its class is learned from tables the runtime
/// itself gave, never written here.</summary>
public partial class ManagedDebugger
{
    /// <summary>Each table checked, by its address, and whether it is the runtime's own, forgotten as a module unloads.</summary>
    private readonly Dictionary<ulong, bool> _tablesChecked = [];

    /// <summary>Where a table holds its class or its canonical table, where a class holds its table, and the bit marking a
    /// canonical table there; null until learned (<see cref="TableShape"/>).</summary>
    private (int Slot, int Back, ulong Tag)? _tableShape;

    /// <summary>Whether the tables the runtime gave disagreed on <see cref="_tableShape"/>, so no table read is trusted.</summary>
    private bool _tableShapeRefused;

    /// <summary>How far into a table and into a class their pointers are looked for.</summary>
    private const int ShapeReach = 64;

    /// <summary>Whether a method table read from a recording or the program's memory is the runtime's own: one the runtime
    /// gave the debugger, or one its own invariant holds in (<see cref="TableShape"/>); false for any other, and for every
    /// one while the shape is not learned.</summary>
    private bool OwnTable(ulong table)
    {
        if (table == 0 || (table & 7) != 0 || _process is not ICorDebugProcess heap)
        {
            return false;
        }
        if (_layouts.TryGetValue(table, out ObjectLayout? read) && read is not null || _tablesChecked.TryGetValue(table, out bool checkedOwn) && checkedOwn)
        {
            return true;
        }
        if (_tablesChecked.ContainsKey(table) || TableShape() is not { } shape)
        {
            return false;
        }
        bool own = Holds(heap, table, shape);
        _tablesChecked[table] = own;
        if (!own)
        {
            _logger?.Invoke($"A method table read from a recording, 0x{table:X}, is none of the runtime's: its value is not read");
        }
        return own;
    }

    /// <summary>Whether the runtime's invariant holds in a table: its class pointing back to it, or, marked an instantiation's,
    /// its canonical table's class pointing back to that.</summary>
    private static bool Holds(ICorDebugProcess heap, ulong table, (int Slot, int Back, ulong Tag) shape)
    {
        ulong slot = Word(heap, table + (ulong)shape.Slot);
        if ((slot & 7) == 0)
        {
            return slot != 0 && Word(heap, slot + (ulong)shape.Back) == table;
        }
        if ((slot & 7) != shape.Tag)
        {
            return false;
        }
        ulong canonical = slot - shape.Tag;
        ulong canonicalClass = Word(heap, canonical + (ulong)shape.Slot);
        return canonicalClass != 0 && (canonicalClass & 7) == 0 && Word(heap, canonicalClass + (ulong)shape.Back) == canonical;
    }

    /// <summary>The 8 bytes of the program's memory at an address, 0 where they could not be read.</summary>
    private static ulong Word(ICorDebugProcess heap, ulong address)
    {
        byte[] bytes = new byte[8];
        return heap.TryReadMemory(new CORDB_ADDRESS(address), 8, bytes, out nuint read) is Cor.S_OK && read == 8 ? BinaryPrimitives.ReadUInt64LittleEndian(bytes) : 0;
    }

    /// <summary>The table shape, learned once from System.Object's and System.String's tables, canonical, and an instantiation's
    /// the program has loaded, whose slot marks its canonical table: the one slot and back offset all three agree on, and that
    /// mark. Null until all three are loaded; refused for good where they agree on none, or on more than one.</summary>
    private (int Slot, int Back, ulong Tag)? TableShape()
    {
        if (_tableShape is not null || _tableShapeRefused)
        {
            return _tableShape;
        }
        if (_process is not ICorDebugProcess heap || _modules.Values.FirstOrDefault(IsCoreLib) is not { } coreLib)
        {
            return null;
        }
        try
        {
            ICorDebugModule module = coreLib.Module;
            if (TypeNamed(module, "System.Object", []) is not { } objectType || TypeNamed(module, "System.String", []) is not { } stringType
                || IdOf(objectType) is not ulong objectTable || IdOf(stringType) is not ulong stringTable
                || Instantiation(module, objectType, stringType) is not ulong instance)
            {
                return null;
            }
            List<(int Slot, int Back, ulong Tag)> agreed = [];
            foreach ((int slot, int back) in Canonical(heap, objectTable).Intersect(Canonical(heap, stringTable)))
            {
                ulong marked = Word(heap, instance + (ulong)slot);
                ulong tag = marked & 7;
                if (tag != 0 && Holds(heap, instance, (slot, back, tag)))
                {
                    agreed.Add((slot, back, tag));
                }
            }
            if (agreed is [var shape])
            {
                _tableShape = shape;
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Method tables hold their class at {shape.Slot}, a class its table at {shape.Back}, an instantiation's canonical table marked {shape.Tag}"));
            }
            else
            {
                _tableShapeRefused = true;
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The runtime's tables agree on {agreed.Count} shapes, so no method table read from a recording is trusted"));
            }
            return _tableShape;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"The runtime's own tables could not be read for their shape: {error.Message}");
            return null;
        }
    }

    /// <summary>Each slot of a canonical table holding a pointer to memory that holds the table back, with where it does.</summary>
    private static HashSet<(int Slot, int Back)> Canonical(ICorDebugProcess heap, ulong table)
    {
        HashSet<(int Slot, int Back)> found = [];
        for (int slot = 8; slot < ShapeReach; slot += 8)
        {
            ulong held = Word(heap, table + (ulong)slot);
            for (int back = 0; held != 0 && (held & 7) == 0 && back < ShapeReach; back += 8)
            {
                if (Word(heap, held + (ulong)back) == table)
                {
                    found.Add((slot, back));
                }
            }
        }
        return found;
    }

    /// <summary>The table of an instantiation over a reference type the program has loaded, which shares its canonical
    /// table's code; null where none of those looked for is loaded yet.</summary>
    private static ulong? Instantiation(ICorDebugModule coreLib, ICorDebugType objectType, ICorDebugType stringType)
    {
        foreach ((string name, ICorDebugType[] arguments) in (ReadOnlySpan<(string, ICorDebugType[])>)
            [("System.Collections.Generic.Dictionary`2", [stringType, objectType]), ("System.Collections.Generic.List`1", [stringType]),
                ("System.Collections.Generic.Dictionary`2", [stringType, stringType]), ("System.Collections.Generic.List`1", [objectType])])
        {
            if (TypeNamed(coreLib, name, arguments) is { } type && IdOf(type) is ulong table)
            {
                return table;
            }
        }
        return null;
    }

    /// <summary>A class of a module's by its full name, instantiated with <paramref name="arguments"/> as a class or, by
    /// <paramref name="element"/>, a value type; null where it has none.</summary>
    private static ICorDebugType? TypeNamed(ICorDebugModule module, string name, ICorDebugType[] arguments, CorElementType element = CorElementType.CLASS) =>
        module.GetMetaDataInterface<IMetaDataImport>().FindTypeDefByNameOrNull(name, mdToken.Nil) is { IsNil: false } definition
            && module.TryGetClassFromToken(definition, out ICorDebugClass type) is Cor.S_OK && type is ICorDebugClass2 generic
            && generic.TryGetParameterizedType(element, (uint)arguments.Length, arguments, out ICorDebugType made) is Cor.S_OK
            ? made : null;

    /// <summary>A type's method table as the runtime gives it; null for one not loaded.</summary>
    private static ulong? IdOf(ICorDebugType type) =>
        type is ICorDebugType2 typed && typed.TryGetTypeID(out COR_TYPEID id) is Cor.S_OK && id.token1 != 0 ? id.token1 : null;

    /// <summary>Forgets every table read and checked, as a module unloads: its types' tables may be freed, and another's
    /// made where one lay.</summary>
    private void ForgetTables()
    {
        _layouts.Clear();
        _tablesChecked.Clear();
        _declaredLayouts.Clear();
    }
}
