using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>A list of COM's (SAFEARRAY), its header as it lies in memory: programs read it there themselves. The bounds of its one row are its last part.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ComList
{
    public ushort Rows, Holds;
    public uint Size, Locks;
    public byte* Items;
    public uint Count;
    public int First;
}

/// <summary>oleaut32's lists of values, of one row each: what a program hands a web page's text over in, and an accessible object its parts. What is put in and what is
/// taken out is a copy, whose texts and objects are its own.</summary>
[Answers(Failed = Results.Failed)]
internal static unsafe class ComLists
{
    /// <summary>What a list holds, as its header says it (FADF_), its kind before the header where that alone doesn't say (HaveKind).</summary>
    private const ushort HaveKind = 0x80, Texts = 0x100, Unknowns = 0x200, Dispatches = 0x400, Values = 0x800;

    private const ushort Text = 8, Dispatch = 9, Value = 12, Unknown = 13, Array = 0x2000, Elsewhere = 0x4000;

    /// <summary>The room before the header, whose last four bytes are the kind, and a value's size with where its own begins.</summary>
    private const int Before = 16, ValueSize = 24, ValueAt = 8;

    public static ComList* SafeArrayCreate(ushort kind, uint rows, uint* bounds)
    {
        if (rows != 1 || bounds == null || SizeOf(kind) is not (> 0 and var size))
        {
            Failures.Tell($"a list of COM's of the kind {kind} and of {rows} rows is not made");
            return null;
        }
        byte* room = (byte*)NativeMemory.AllocZeroed((nuint)(Before + sizeof(ComList)));
        *(uint*)(room + Before - sizeof(uint)) = kind;
        ComList* made = (ComList*)(room + Before);
        ushort holds = kind switch { Text => Texts, Unknown => Unknowns, Dispatch => Dispatches, Value => Values, _ => 0 };
        *made = new ComList { Rows = 1, Holds = (ushort)(HaveKind | holds), Size = (uint)size, Items = (byte*)NativeMemory.AllocZeroed(Math.Max(1, bounds[0]), (nuint)size), Count = bounds[0], First = (int)bounds[1] };
        return made;
    }

    public static ComList* SafeArrayCreateEx(ushort kind, uint rows, uint* bounds, void* more) => SafeArrayCreate(kind, rows, bounds);

    public static int SafeArrayDestroy(ComList* list)
    {
        if (list == null)
        {
            return Results.Ok;
        }
        if (list->Locks > 0)
        {
            return Locked;
        }
        ushort kind = KindOf(list);
        for (uint i = 0; i < list->Count; i++)
        {
            LetGo(kind, list->Items + (i * list->Size));
        }
        NativeMemory.Free(list->Items);
        NativeMemory.Free((byte*)list - Before);
        return Results.Ok;
    }

    public static int SafeArrayGetVartype(ComList* list, ushort* kind)
    {
        *kind = KindOf(list);
        return Results.Ok;
    }

    public static int SafeArrayLock(ComList* list)
    {
        list->Locks++;
        return Results.Ok;
    }

    public static int SafeArrayUnlock(ComList* list)
    {
        if (list->Locks == 0)
        {
            return Unexpected;
        }
        list->Locks--;
        return Results.Ok;
    }

    public static int SafeArrayGetElement(ComList* list, int* at, void* into)
    {
        if (ItemOf(list, *at) is var item && item == null)
        {
            return NotThere;
        }
        Copy(KindOf(list), item, (byte*)into, list->Size);
        return Results.Ok;
    }

    /// <summary>A text or an object is handed over itself, and any other value by where it is.</summary>
    public static int SafeArrayPutElement(ComList* list, int* at, void* given)
    {
        if (ItemOf(list, *at) is var item && item == null)
        {
            return NotThere;
        }
        ushort kind = KindOf(list);
        byte* held = stackalloc byte[ValueSize];
        new Span<byte>(item, (int)list->Size).CopyTo(new Span<byte>(held, ValueSize));
        Copy(kind, kind is Text or Dispatch or Unknown ? (byte*)&given : (byte*)given, item, list->Size);
        LetGo(kind, held);
        return Results.Ok;
    }

    private const int NotThere = unchecked((int)0x8002000B), Locked = unchecked((int)0x8002000D), Unexpected = unchecked((int)0x8000FFFF);

    private static ushort KindOf(ComList* list) => (ushort)*(uint*)((byte*)list - sizeof(uint));

    private static byte* ItemOf(ComList* list, int at) => at < list->First || (long)at - list->First >= list->Count ? null : list->Items + (((long)at - list->First) * list->Size);

    /// <summary>How many bytes one of a kind takes in a list (VARENUM); 0 for a kind none is made of.</summary>
    private static int SizeOf(ushort kind) => kind switch
    {
        16 or 17 => 1, 2 or 11 or 18 => 2, 3 or 4 or 10 or 19 or 22 or 23 => 4, 5 or 6 or 7 or Text or Dispatch or Unknown or 20 or 21 => 8, 14 => 16, Value => ValueSize, _ => 0,
    };

    /// <summary>Lets go of what one of a list's holds.</summary>
    private static void LetGo(ushort kind, byte* item)
    {
        if (kind == Value)
        {
            _ = ComCalls.PropVariantClear((ushort*)item);
        }
        else if (kind == Text)
        {
            Marshal.FreeBSTR(*(nint*)item);
        }
        else if (kind is Dispatch or Unknown && *(nint*)item != 0)
        {
            Marshal.Release(*(nint*)item);
        }
    }

    private static void Copy(ushort kind, byte* from, byte* into, uint size)
    {
        Buffer.MemoryCopy(from, into, size, size);
        nint held = kind == Value ? *(nint*)(from + ValueAt) : kind is Text or Dispatch or Unknown ? *(nint*)from : 0;
        ushort of = kind == Value ? *(ushort*)from : kind;
        byte* at = kind == Value ? into + ValueAt : into;
        if (held == 0)
        {
            return;
        }
        if (of == Text)
        {
            const int Letter = sizeof(char);
            // Its length lies before it, as it may hold what would end another text.
            *(nint*)at = Marshal.StringToBSTR(new string((char*)held, 0, *(int*)(held - sizeof(int)) / Letter));
        }
        else if (of is Dispatch or Unknown)
        {
            Marshal.AddRef(held);
        }
        else if ((of & (Array | Elsewhere)) == Array)
        {
            *(nint*)at = (nint)CopyOf((ComList*)held);
        }
    }

    private static ComList* CopyOf(ComList* list)
    {
        uint* bounds = stackalloc uint[] { list->Count, (uint)list->First };
        ushort kind = KindOf(list);
        ComList* made = SafeArrayCreate(kind, 1, bounds);
        for (uint i = 0; made != null && i < list->Count; i++)
        {
            Copy(kind, list->Items + (i * list->Size), made->Items + (i * list->Size), list->Size);
        }
        return made;
    }
}
