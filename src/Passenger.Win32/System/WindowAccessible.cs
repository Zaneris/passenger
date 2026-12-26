using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>IAccessible with the calls of IDispatch before its own, in their table's order.</summary>
[GeneratedComInterface, Guid("618736E0-3C3D-11CF-810C-00AA00389B71")]
internal unsafe partial interface IWindowAccessible
{
    /// <summary>VARIANT: which of a window's parts is asked of, itself or a child by its number.</summary>
    [StructLayout(LayoutKind.Sequential)]
    struct Which
    {
        public ushort Kind, First, Second, Third;
        public nint Value, More;
    }

    [PreserveSig]
    int GetTypeInfoCount(uint* count);

    [PreserveSig]
    int GetTypeInfo(uint index, uint language, nint* made);

    [PreserveSig]
    int GetIDsOfNames(Guid* reserved, nint* names, uint count, uint language, int* members);

    [PreserveSig]
    int Invoke(int member, Guid* reserved, uint language, ushort flags, nint arguments, nint result, nint failure, uint* wrong);

    [PreserveSig]
    int GetParent(nint* made);

    [PreserveSig]
    int GetChildCount(int* count);

    [PreserveSig]
    int GetChild(Which child, nint* made);

    [PreserveSig]
    int GetName(Which child, nint* text);

    [PreserveSig]
    int GetValue(Which child, nint* text);

    [PreserveSig]
    int GetDescription(Which child, nint* text);

    [PreserveSig]
    int GetRole(Which child, Which* role);

    [PreserveSig]
    int GetState(Which child, Which* state);

    [PreserveSig]
    int GetHelp(Which child, nint* text);

    [PreserveSig]
    int GetHelpTopic(nint* file, Which child, int* topic);

    [PreserveSig]
    int GetShortcut(Which child, nint* text);

    [PreserveSig]
    int GetFocus(Which* child);

    [PreserveSig]
    int GetSelection(Which* children);

    [PreserveSig]
    int GetDefaultAction(Which child, nint* text);

    [PreserveSig]
    int Select(int how, Which child);

    [PreserveSig]
    int GetLocation(int* left, int* top, int* width, int* height, Which child);

    [PreserveSig]
    int Navigate(int way, Which from, Which* to);

    [PreserveSig]
    int HitTest(int x, int y, Which* child);

    [PreserveSig]
    int DoDefaultAction(Which child);

    [PreserveSig]
    int SetName(Which child, nint text);

    [PreserveSig]
    int SetValue(Which child, nint text);
}

/// <summary>What the system itself says of a window to who reads the screen, which Windows Forms builds what it says itself on: where it is, how it stands, and what the rows
/// of a list box and the tabs of a strip are (<see cref="SystemSays"/>).</summary>
[GeneratedComClass]
internal sealed unsafe partial class WindowAccessible(nint handle, bool isWhole) : IWindowAccessible
{
    /// <summary>DISP_E_MEMBERNOTFOUND, which the system answers what a window has none of.</summary>
    private const int HasNone = unchecked((int)0x80020003);

    public int GetLocation(int* left, int* top, int* width, int* height, IWindowAccessible.Which child)
    {
        (*left, *top, *width, *height) = (0, 0, 0, 0);
        if (Desk.Of(handle) is not { } window)
        {
            return Results.Failed;
        }
        if (child.Value != 0)
        {
            if (SystemSays.RowAt(window, (int)child.Value - 1) is not { } row)
            {
                return Results.Failed;
            }
            (*left, *top, *width, *height) = (window.ClientCorner.X + row.Left, window.ClientCorner.Y + row.Top, row.Width, row.Height);
            return Results.Ok;
        }
        Point corner = isWhole ? window.Corner : window.ClientCorner;
        Rect place = isWhole ? window.Bounds : window.Client;
        (*left, *top, *width, *height) = (corner.X, corner.Y, place.Width, place.Height);
        return Results.Ok;
    }

    public int GetChildCount(int* count)
    {
        *count = 0;
        return Results.Ok;
    }

    public int GetTypeInfoCount(uint* count)
    {
        *count = 0;
        return Results.Ok;
    }

    public int GetTypeInfo(uint index, uint language, nint* made) => Results.NotImplemented;

    public int GetIDsOfNames(Guid* reserved, nint* names, uint count, uint language, int* members) => Results.NotImplemented;

    public int Invoke(int member, Guid* reserved, uint language, ushort flags, nint arguments, nint result, nint failure, uint* wrong) => Results.NotImplemented;

    public int GetParent(nint* made) => None(made);

    public int GetChild(IWindowAccessible.Which child, nint* made) => None(made);

    public int GetName(IWindowAccessible.Which child, nint* text) => None(text);

    public int GetValue(IWindowAccessible.Which child, nint* text)
    {
        if (child.Value != 0 || Desk.Of(handle) is not { } window || SystemSays.ValueOf(window) is not { } value)
        {
            return None(text);
        }
        *text = Marshal.StringToBSTR(value);
        return Results.Ok;
    }

    public int GetDescription(IWindowAccessible.Which child, nint* text) => None(text);

    public int GetRole(IWindowAccessible.Which child, IWindowAccessible.Which* role) => Number(Desk.Of(handle) is { } window ? SystemSays.RoleOf(window, (int)child.Value) : null, role);

    public int GetState(IWindowAccessible.Which child, IWindowAccessible.Which* state) => Number(Desk.Of(handle) is { } window ? (int?)SystemSays.StateOf(window, (int)child.Value) : null, state);

    private static int Number(int? found, IWindowAccessible.Which* into)
    {
        const ushort Whole = 3;
        if (found is not { } number)
        {
            return None(into);
        }
        *into = new IWindowAccessible.Which { Kind = Whole, Value = number };
        return Results.Ok;
    }

    public int GetHelp(IWindowAccessible.Which child, nint* text) => None(text);

    public int GetHelpTopic(nint* file, IWindowAccessible.Which child, int* topic)
    {
        *topic = 0;
        return None(file);
    }

    public int GetShortcut(IWindowAccessible.Which child, nint* text) => None(text);

    public int GetFocus(IWindowAccessible.Which* child) => None(child);

    public int GetSelection(IWindowAccessible.Which* children) => None(children);

    public int GetDefaultAction(IWindowAccessible.Which child, nint* text) => None(text);

    public int Select(int how, IWindowAccessible.Which child) => HasNone;

    public int Navigate(int way, IWindowAccessible.Which from, IWindowAccessible.Which* to) => None(to);

    /// <summary>The window itself by the number 0, where the point is on it.</summary>
    public int HitTest(int x, int y, IWindowAccessible.Which* child)
    {
        const ushort Number = 3;
        *child = default;
        int left, top, width, height;
        if (GetLocation(&left, &top, &width, &height, default) != Results.Ok || !new Rect(left, top, left + width, top + height).Holds(new Point(x, y)))
        {
            return Results.False;
        }
        child->Kind = Number;
        return Results.Ok;
    }

    public int DoDefaultAction(IWindowAccessible.Which child) => HasNone;

    public int SetName(IWindowAccessible.Which child, nint text) => HasNone;

    public int SetValue(IWindowAccessible.Which child, nint text) =>
        child.Value == 0 && Desk.Of(handle) is { } window && SystemSays.Do(window, SaidDeed.Write, Marshal.PtrToStringBSTR(text)) ? Results.Ok : HasNone;

    private static int None(nint* into)
    {
        *into = 0;
        return HasNone;
    }

    private static int None(IWindowAccessible.Which* into)
    {
        *into = default;
        return HasNone;
    }
}
