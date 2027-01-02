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

    /// <summary>What the system calls a press of a button, in English alone as the parts it is a deed of.</summary>
    private const string Press = "Press";

    private SystemPart[] Parts => !isWhole && Desk.Of(handle) is { } window ? SystemParts.Of(window) : [];

    private SystemPart? PartOf(IWindowAccessible.Which child) => child.Value > 0 && Parts is var parts && child.Value <= parts.Length ? parts[(int)child.Value - 1] : null;

    public int GetLocation(int* left, int* top, int* width, int* height, IWindowAccessible.Which child)
    {
        (*left, *top, *width, *height) = (0, 0, 0, 0);
        if (Desk.Of(handle) is not { } window)
        {
            return Results.Failed;
        }
        if (PartOf(child) is { } part)
        {
            if (part.Place is not { } there)
            {
                return Results.False;
            }
            (*left, *top, *width, *height) = (window.ClientCorner.X + there.Left, window.ClientCorner.Y + there.Top, there.Width, there.Height);
            return Results.Ok;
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

    /// <summary>A bar's parts, and of a window no control of the system's the windows in it. Of a list or a box none are told: Windows Forms tells its rows itself, and a reader would hear of them twice.</summary>
    public int GetChildCount(int* count)
    {
        *count = Desk.Of(handle) is { } window ? Parts.Length + Held(window).Length : 0;
        return Results.Ok;
    }

    /// <summary>Whether the windows in a window are told on this thread: to an app that asks, and not as a reader is told of it.</summary>
    internal static bool TellsWindows
    {
        get => !hidesWindows;
        set => hidesWindows = !value;
    }

    [ThreadStatic]
    private static bool hidesWindows;

    private Window[] Held(Window window) => isWhole || !TellsWindows || window.State is SystemControl ? [] : [.. window.Children];

    public int GetTypeInfoCount(uint* count)
    {
        *count = 0;
        return Results.Ok;
    }

    public int GetTypeInfo(uint index, uint language, nint* made) => Results.NotImplemented;

    public int GetIDsOfNames(Guid* reserved, nint* names, uint count, uint language, int* members) => Results.NotImplemented;

    public int Invoke(int member, Guid* reserved, uint language, ushort flags, nint arguments, nint result, nint failure, uint* wrong) => Results.NotImplemented;

    /// <summary>Of what is in a window the window itself, and of that what is in the one it lies in.</summary>
    public int GetParent(nint* made)
    {
        *made = 0;
        Window? of = Desk.Of(handle) is { } window ? isWhole ? window.Parent : window : null;
        return of is null ? Results.False : ComCalls.Made(new WindowAccessible(of.Handle, !isWhole), typeof(IWindowAccessible).GUID, made);
    }

    /// <summary>A part or a row is no object of its own, and a window in it is.</summary>
    public int GetChild(IWindowAccessible.Which child, nint* made)
    {
        *made = 0;
        if (isWhole || child.Value <= 0 || Desk.Of(handle) is not { } window)
        {
            return Results.InvalidArgument;
        }
        int held = (int)child.Value - 1 - Parts.Length;
        return held < 0 ? Results.False : Held(window) is var all && held >= all.Length ? Results.InvalidArgument : ComCalls.Made(new WindowAccessible(all[held].Handle, isWhole: true), typeof(IWindowAccessible).GUID, made);
    }

    public int GetName(IWindowAccessible.Which child, nint* text) => Words(PartOf(child)?.Name ?? (child.Value == 0 && Desk.Of(handle) is { } window ? NameOf(window) : null), text);

    /// <summary>A program's own window is called by its text, as is a button's or a label's; an edit box's has an empty name as a whole, as what is in it is its value.</summary>
    private string? NameOf(Window window) => !isWhole || window.State is PushButton or StaticText ? SystemSays.NameOf(window) : window.State is EditBox ? string.Empty : window.State is SystemControl || window.Text.Length == 0 ? null : window.Text;

    public int GetValue(IWindowAccessible.Which child, nint* text)
    {
        return isWhole || child.Value != 0 || Desk.Of(handle) is not { } window || SystemSays.ValueOf(window) is not { } value ? None(text) : Words(value, text);
    }

    public int GetDescription(IWindowAccessible.Which child, nint* text) => Words(PartOf(child)?.About, text);

    public int GetRole(IWindowAccessible.Which child, IWindowAccessible.Which* role)
    {
        const int Thumb = 0x27, Button = 0x2B, Whole = 0x9;
        return Number(isWhole ? child.Value == 0 ? Whole : null : PartOf(child) is { } part ? part.Press is null ? Thumb : Button : Desk.Of(handle) is { } window ? SystemSays.RoleOf(window, (int)child.Value) : null, role);
    }

    public int GetState(IWindowAccessible.Which child, IWindowAccessible.Which* state) =>
        Number(Desk.Of(handle) is not { } window ? null : isWhole && child.Value == 0 ? (int)((window.IsEnabled ? 0 : SaidStates.Unavailable) | (window.IsVisible ? 0 : SaidStates.Invisible) | SaidStates.Focusable) : PartOf(child) is { } part ? (int)((window.IsEnabled ? 0 : SaidStates.Unavailable) | (part.IsSeen ? 0 : SaidStates.Invisible)) : (int?)SystemSays.StateOf(window, (int)child.Value), state);

    /// <summary>A text handed over, or that there is none.</summary>
    private static int Words(string? words, nint* into)
    {
        *into = words is null ? 0 : Marshal.StringToBSTR(words);
        return words is null ? Results.False : Results.Ok;
    }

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
        (*topic, *file) = (0, 0);
        return Results.False;
    }

    public int GetShortcut(IWindowAccessible.Which child, nint* text) => child.Value != 0 ? None(text) : Words(!isWhole && Desk.Of(handle) is { } window ? SystemSays.ShortcutOf(window) : null, text);

    public int GetFocus(IWindowAccessible.Which* child) => None(child);

    public int GetSelection(IWindowAccessible.Which* children) => None(children);

    public int GetDefaultAction(IWindowAccessible.Which child, nint* text) =>
        PartOf(child) is { Press: null } ? None(text) : Words(PartOf(child) is not null ? Press : null, text);

    public int Select(int how, IWindowAccessible.Which child) => HasNone;

    /// <summary>From a part to the one beside it along the bar, or the one before it or after; and from a track bar itself to its first and its last.</summary>
    public int Navigate(int way, IWindowAccessible.Which from, IWindowAccessible.Which* to)
    {
        const int Up = 1, Down = 2, Left = 3, Right = 4, Next = 5, Previous = 6, First = 7, Last = 8;
        const ushort Number = 3;
        *to = default;
        SystemPart[] parts = Parts;
        bool isUpright = parts.Length > 0 && Desk.Of(handle) is { } window && window.Client.Height > window.Client.Width;
        if (from.Value == 0 && way is First or Last && Desk.Of(handle) is { } holder && Held(holder) is { Length: > 0 } held)
        {
            return Object(way == First ? held[0] : held[^1], to);
        }
        int found = from.Value > parts.Length ? 0 : from.Value == 0
            ? Desk.Of(handle) is { State: TrackBar } ? way switch { First => SystemParts.Beside(parts, 0, 1), Last => SystemParts.Beside(parts, parts.Length + 1, -1), _ => 0 } : 0
            : way is Next || way == (isUpright ? Down : Right) ? SystemParts.Beside(parts, (int)from.Value, 1) : way is Previous || way == (isUpright ? Up : Left) ? SystemParts.Beside(parts, (int)from.Value, -1) : 0;
        if (found == 0)
        {
            return Results.False;
        }
        *to = new IWindowAccessible.Which { Kind = Number, Value = found };
        return Results.Ok;
    }

    /// <summary>The window itself by the number 0, where the point is on it, or the part of a scroll bar there.</summary>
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
        if (Desk.Of(handle) is { State: ScrollBarControl } bar)
        {
            Point at = new(x - bar.ClientCorner.X, y - bar.ClientCorner.Y);
            child->Value = Array.FindIndex(Parts, part => part.Place is { } place && place.Holds(at)) + 1;
        }
        else if (Desk.Of(handle) is { } window && Held(window).FirstOrDefault(each => each.IsVisible && new Rect(each.Corner.X, each.Corner.Y, each.Corner.X + each.Bounds.Width, each.Corner.Y + each.Bounds.Height).Holds(new Point(x, y))) is { } held)
        {
            return Object(held, child);
        }
        return Results.Ok;
    }

    /// <summary>A window in this one, as an object of its own.</summary>
    private static int Object(Window window, IWindowAccessible.Which* into)
    {
        const ushort Object = 9;
        nint made;
        int came = ComCalls.Made(new WindowAccessible(window.Handle, isWhole: true), typeof(IWindowAccessible).GUID, &made);
        *into = came == Results.Ok ? new IWindowAccessible.Which { Kind = Object, Value = made } : default;
        return came;
    }

    public int DoDefaultAction(IWindowAccessible.Which child)
    {
        if (Desk.Of(handle) is not { } window || child.Value > 0 && PartOf(child) is null)
        {
            return Results.InvalidArgument;
        }
        if (child.Value == 0)
        {
            return !isWhole && window.State is PushButton && SystemSays.Do(window, SaidDeed.Press, string.Empty) ? Results.Ok : HasNone;
        }
        if (PartOf(child)!.Press is not { } press)
        {
            return HasNone;
        }
        if (!window.IsEnabled)
        {
            return Results.False;
        }
        press();
        return Results.Ok;
    }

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
