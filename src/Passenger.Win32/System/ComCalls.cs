using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>ole32 and oleaut32: the clipboard within the program, the table interfaces are kept in for another thread, a picture
/// read from a stream, and what is dragged from window to window.</summary>
[Answers(Failed = Results.Failed)]
internal static unsafe class ComCalls
{
    private static readonly StrategyBasedComWrappers Wrappers = new();
    private static readonly Guid InterfaceTable = new("00000323-0000-0000-C000-000000000046");
    private static readonly Guid OpenDialog = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"), SaveDialog = new("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B");
    private static readonly Guid Completer = new("00BB2763-6A77-11D0-A535-00C04FD7D062"), Browser = new("8856F961-340A-11D0-A96B-00C04FD705A2");
    private static readonly KeptInterfaces Kept = new();

    /// <summary>One of an object's interfaces, as a COM caller holds it.</summary>
    private static int Face(object held, Guid asked, nint* made) => Face(held, &asked, made);

    private static int Face(object held, Guid* asked, nint* made)
    {
        nint unknown = Wrappers.GetOrCreateComInterfaceForObject(held, CreateComInterfaceFlags.None);
        int got = Marshal.QueryInterface(unknown, in *asked, out *made);
        Marshal.Release(unknown);
        return got;
    }

    /// <summary>An object made here as one of its interfaces, for a COM caller to let go of.</summary>
    internal static int Made(object held, Guid face, nint* into) => Face(held, face, into);

    /// <summary>The object made here that a COM caller hands back; null for one of another's.</summary>
    internal static T? Held<T>(nint given) where T : class => ComWrappers.TryGetObject(given, out object? held) ? held as T : null;

    /// <summary>An object of the caller's as one of the interfaces known here; null where it has none such.</summary>
    internal static T? Given<T>(nint given) where T : class => given == 0 ? null : Wrappers.GetOrCreateObjectForComInstance(given, CreateObjectFlags.None) as T;

    public static int OleInitialize(nint reserved) => Results.Ok;

    /// <summary>Lets go of what a value holds, a text or an object, and leaves it with none.</summary>
    public static int PropVariantClear(ushort* value)
    {
        const int Size = 24, At = 8;
        const ushort Text = 8, Dispatch = 9, Unknown = 13, Array = 0x2000, Elsewhere = 0x4000;
        if (value == null)
        {
            return Results.Ok;
        }
        nint held = *(nint*)((byte*)value + At);
        if (*value == Text)
        {
            Marshal.FreeBSTR(held);
        }
        else if (*value is Dispatch or Unknown && held != 0)
        {
            Marshal.Release(held);
        }
        else if ((*value & (Array | Elsewhere)) == Array)
        {
            ComLists.SafeArrayDestroy((ComList*)held);
        }
        new Span<byte>(value, Size).Clear();
        return Results.Ok;
    }

    public static void OleUninitialize()
    {
    }

    public static int RegisterDragDrop(nint window, nint target) => Dragging.Register(window, target);

    public static int RevokeDragDrop(nint window) => Dragging.Revoke(window);

    public static int DoDragDrop(nint data, nint source, uint allowed, uint* done) => Dragging.Do(data, source, allowed, done);

    [Same]
    public static int CoRegisterMessageFilter(nint filter, nint* before)
    {
        if (before != null)
        {
            *before = 0;
        }
        return Results.Ok;
    }

    public static int OleGetClipboard(nint* data) => Clip.Get(data);

    public static int OleSetClipboard(nint data)
    {
        Clip.Hold(data, data == 0 ? null : Clip.Read(data));
        return Results.Ok;
    }

    public static int OleFlushClipboard()
    {
        Clip.Flush();
        return Results.Ok;
    }

    public static int OleIsCurrentClipboard(nint data) => Clip.IsHeld(data) ? Results.Ok : Results.False;

    public static void ReleaseStgMedium(ClipMedium* medium) => Clip.Release(medium);

    /// <summary>The classes made here are the table interfaces are kept in, the dialogs for files and what completes a box's text; any other is not registered.</summary>
    public static int CoCreateInstance(Guid* which, nint outer, uint context, Guid* face, nint* made)
    {
        if (*which == InterfaceTable)
        {
            return Face(Kept, face, made);
        }
        if (*which == OpenDialog || *which == SaveDialog)
        {
            return Face(*which == OpenDialog ? new FileOpenDialog() : new FileSaveDialog(), face, made);
        }
        if (*which == Completer)
        {
            return Face(new Completing(), face, made);
        }
        if (*which == Browser && Answers.BrowserMade?.Invoke() is { } browser and not 0)
        {
            return Given(browser, face, made);
        }
        if (Answers.StandInMade is { } stands && HostedControls.WantStandIn())
        {
            return Given(stands(*which), face, made);
        }
        Failures.Tell($"no class {*which} is registered");
        *made = 0;
        return Results.NotRegistered;
    }

    private static int Given(nint held, Guid* face, nint* made)
    {
        int got = Marshal.QueryInterface(held, in *face, out *made);
        Marshal.Release(held);
        return got;
    }

    /// <summary>No class is registered with a maker of its own: a control that has a licence is asked for by it first, and then as any other.</summary>
    [Same]
    public static int CoGetClassObject(Guid* which, uint context, void* server, Guid* face, nint* made)
    {
        *made = 0;
        return Results.NotRegistered;
    }

    /// <summary>A form that kept an ActiveX control's state in a storage is told that there is no room for one, and goes on without.</summary>
    [Same]
    public static int CreateILockBytesOnHGlobal(nint memory, int frees, nint* made)
    {
        const int NoRoom = unchecked((int)0x8007000E);
        *made = 0;
        return NoRoom;
    }

    /// <summary>A picture of an icon (PICTDESC: its size, its kind and its handle), or an empty one for a stream to fill.</summary>
    public static int OleCreatePictureIndirect(void* described, Guid* face, int own, nint* made)
    {
        const uint Icon = 3;
        nint icon = described != null && ((uint*)described)[1] == Icon ? ((nint*)described)[1] : 0;
        return Face(new OlePicture(icon, own != 0), face, made);
    }

    /// <summary>A library of types by its number: Windows Forms asks for the one of its accessible objects as it makes the first of them, and for nothing in it.</summary>
    public static int LoadRegTypeLib(Guid* which, ushort major, ushort minor, uint language, nint* made) => Face(new TypeLibrary(), typeof(ITypeLibrary).GUID, made);

    /// <summary>What the system itself says of a window, or of its client area, to who reads the screen; one of no window's parts by its number is none.</summary>
    public static int CreateStdAccessibleObject(nint window, int which, Guid* face, nint* made)
    {
        const int Whole = 0, Last = -12;
        *made = 0;
        if (which is > Whole or < Last)
        {
            return Results.InvalidArgument;
        }
        return *face == typeof(IWindowAccessible).GUID && Desk.Of(window) is not null ? Face(new WindowAccessible(window, which == Whole), face, made) : Results.NoInterface;
    }

    public static void SysFreeString(nint text) => Marshal.FreeBSTR(text);

    /// <summary>A WinRT class is none here: its name is taken, and no object of it made.</summary>
    [Same]
    public static int WindowsCreateString(char* text, uint length, nint* made)
    {
        *made = 1;
        return Results.Ok;
    }

    public static int WindowsDeleteString(nint text) => Results.Ok;

    /// <summary>Has COM ready for a thread that never asked for it, until that is taken back: .NET's own way to Windows' classes (WinRT.Runtime) asks so once, and takes it back in a finalizer,
    /// where a function that isn't there would end the app.</summary>
    public static int CoIncrementMTAUsage(nint* cookie)
    {
        if (cookie == null)
        {
            return Results.InvalidArgument;
        }
        *cookie = 1;
        return Results.Ok;
    }

    public static int CoDecrementMTAUsage(nint cookie) => Results.Ok;

    [Same]
    public static int RoActivateInstance(nint type, nint* made)
    {
        *made = 0;
        return Results.NotRegistered;
    }
}

/// <summary>IDataObject, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("0000010E-0000-0000-C000-000000000046")]
internal partial interface IDataHeld
{
    [PreserveSig]
    int GetData(nint format, nint into);

    [PreserveSig]
    int GetDataHere(nint format, nint into);

    [PreserveSig]
    int QueryGetData(nint format);

    [PreserveSig]
    int GetCanonicalFormat(nint format, nint into);

    [PreserveSig]
    int SetData(nint format, nint data, int release);

    [PreserveSig]
    int EnumFormats(uint direction, out nint formats);

    [PreserveSig]
    int Advise(nint format, uint flags, nint sink, out uint connection);

    [PreserveSig]
    int Unadvise(uint connection);

    [PreserveSig]
    int EnumAdvise(out nint advised);
}

/// <summary>The clipboard where nothing is on it: it has no format asked for.</summary>
[GeneratedComClass]
internal sealed partial class NothingClipped : IDataHeld
{
    public int GetData(nint format, nint into) => Results.NoFormat;

    public int GetDataHere(nint format, nint into) => Results.NoFormat;

    public int QueryGetData(nint format) => Results.NoFormat;

    public int GetCanonicalFormat(nint format, nint into) => Results.NotImplemented;

    public int SetData(nint format, nint data, int release) => Results.NotImplemented;

    public int EnumFormats(uint direction, out nint formats)
    {
        formats = 0;
        return Results.NotImplemented;
    }

    public int Advise(nint format, uint flags, nint sink, out uint connection)
    {
        connection = 0;
        return Results.NoAdvise;
    }

    public int Unadvise(uint connection) => Results.NoAdvise;

    public int EnumAdvise(out nint advised)
    {
        advised = 0;
        return Results.NoAdvise;
    }
}

/// <summary>IGlobalInterfaceTable, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("00000146-0000-0000-C000-000000000046")]
internal unsafe partial interface IInterfaceTable
{
    [PreserveSig]
    int Register(nint unknown, Guid* face, out uint cookie);

    [PreserveSig]
    int Revoke(uint cookie);

    [PreserveSig]
    int Get(uint cookie, Guid* face, out nint made);
}

/// <summary>The table interfaces are kept in, each held by a number until it is taken out.</summary>
[GeneratedComClass]
internal sealed unsafe partial class KeptInterfaces : IInterfaceTable
{
    private readonly ConcurrentDictionary<uint, nint> held = new();
    private uint next;

    public int Register(nint unknown, Guid* face, out uint cookie)
    {
        Marshal.AddRef(unknown);
        cookie = Interlocked.Increment(ref next);
        held[cookie] = unknown;
        return Results.Ok;
    }

    public int Revoke(uint cookie)
    {
        if (!held.TryRemove(cookie, out nint unknown))
        {
            return Results.InvalidArgument;
        }
        Marshal.Release(unknown);
        return Results.Ok;
    }

    public int Get(uint cookie, Guid* face, out nint made)
    {
        made = 0;
        return held.TryGetValue(cookie, out nint unknown) ? Marshal.QueryInterface(unknown, in *face, out made) : Results.InvalidArgument;
    }
}
