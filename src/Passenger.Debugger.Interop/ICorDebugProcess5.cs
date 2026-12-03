#nullable enable

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>
/// <para>Extends the ICorDebugProcess interface to read the managed heap's objects and the runtime's layout of its types.</para>
/// <para>Documentation adapted from <see href="https://learn.microsoft.com/dotnet/core/unmanaged-api/debugging/icordebug/icordebugprocess5-interface">Microsoft Learn</see>.</para>
/// </summary>
[GeneratedComInterface]
[NativeMarshalling(typeof(InterfacePointers<ICorDebugProcess5>))]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("21E9D9C0-FCB8-11DF-8CFF-0800200C9A66")]
public partial interface ICorDebugProcess5
{
    /// <summary>GetGCHeapInformation, which Passenger does not call.</summary>
    [PreserveSig]
    int TryGetGCHeapInformation(out COR_HEAPINFO heapInfo);

    /// <summary>EnumerateHeap, which Passenger does not call.</summary>
    [PreserveSig]
    int TryEnumerateHeap(out nint objects);

    /// <summary>EnumerateHeapRegions, which Passenger does not call.</summary>
    [PreserveSig]
    int TryEnumerateHeapRegions(out nint regions);

    /// <summary>The object at a managed heap address.</summary>
    [PreserveSig]
    int TryGetObject(CORDB_ADDRESS address, out ICorDebugObjectValue? value);

    /// <summary>EnumerateGCReferences, which Passenger does not call.</summary>
    [PreserveSig]
    int TryEnumerateGCReferences([MarshalAs(UnmanagedType.Bool)] bool weak, out nint references);

    /// <summary>EnumerateHandles, which Passenger does not call.</summary>
    [PreserveSig]
    int TryEnumerateHandles(int types, out nint handles);

    /// <summary>The type of the object at a managed heap address, as a COR_TYPEID: its method table's address.</summary>
    [PreserveSig]
    int TryGetTypeID(CORDB_ADDRESS address, out COR_TYPEID id);

    /// <summary>The type a COR_TYPEID names.</summary>
    [PreserveSig]
    int TryGetTypeForTypeID(COR_TYPEID id, out ICorDebugType? type);

    /// <summary>An array type's layout: its elements' type and size, and where its first element lies.</summary>
    [PreserveSig]
    int TryGetArrayLayout(COR_TYPEID id, out COR_ARRAY_LAYOUT layout);

    /// <summary>A type's size, its base type and its kind.</summary>
    [PreserveSig]
    int TryGetTypeLayout(COR_TYPEID id, out COR_TYPE_LAYOUT layout);

    /// <summary>A type's own instance fields, as many as <paramref name="count"/>, and how many it has with none given.</summary>
    [PreserveSig]
    int TryGetTypeFields(COR_TYPEID id, uint count, [MarshalUsing(CountElementName = nameof(count))] [Out] COR_FIELD[]? fields, out uint needed);
}

/// <summary>What the runtime says of its garbage collector's heaps, as it writes it: whether they can be walked now, a
/// pointer's size, how many heaps there are, whether it collects concurrently, and its kind (CorDebugGCType).</summary>
public struct COR_HEAPINFO
{
    public int areGCStructuresValid;
    public uint pointerSize;
    public uint numHeaps;
    public int concurrent;
    public int gcType;
}

/// <summary>An array type's layout as the runtime writes it: its elements' type and kind, where its first element, its
/// count and its ranks lie in an array, and their sizes.</summary>
public struct COR_ARRAY_LAYOUT
{
    public COR_TYPEID componentID;
    public CorElementType componentType;
    public uint firstElementOffset;
    public uint elementSize;
    public uint countOffset;
    public uint rankSize;
    public uint numRanks;
    public uint rankOffset;
}

/// <summary>A type's layout as the runtime keeps it: its base type, its size, its own fields' count, where a boxed value
/// of it begins, and its kind.</summary>
public struct COR_TYPE_LAYOUT
{
    public COR_TYPEID parentID;
    public uint objectSize;
    public uint numFields;
    public uint boxOffset;
    public CorElementType type;
}

/// <summary>A field of a type's: its token, its offset (from an object's start, its type's pointer first; from a value's
/// start), its type and its kind.</summary>
public struct COR_FIELD
{
    public int token;
    public uint offset;
    public COR_TYPEID id;
    public CorElementType fieldType;
}
