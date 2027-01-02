using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>IDropTarget, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("00000122-0000-0000-C000-000000000046")]
internal unsafe partial interface IDropsTaken
{
    [PreserveSig]
    int DragEnter(nint data, uint keys, Point at, uint* effect);

    [PreserveSig]
    int DragOver(uint keys, Point at, uint* effect);

    [PreserveSig]
    int DragLeave();

    [PreserveSig]
    int Drop(nint data, uint keys, Point at, uint* effect);
}

/// <summary>IDropSource, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("00000121-0000-0000-C000-000000000046")]
internal partial interface IDragged
{
    [PreserveSig]
    int QueryContinueDrag(int escape, uint keys);

    [PreserveSig]
    int GiveFeedback(uint effect);
}

/// <summary>What a control of the system's drags: it goes on until the button it began with goes up, or Escape is pressed, and looks as always. Where its program lets
/// nothing be dragged out of it, it is taken back at the end.</summary>
[GeneratedComClass]
internal sealed partial class DraggedBySystem(bool mayDrop) : IDragged
{
    public int QueryContinueDrag(int escape, uint keys)
    {
        const uint Left = 0x1;
        return (keys & Left) != 0 && escape == 0 ? Results.Ok : escape == 0 && mayDrop ? Dragging.Drops : Dragging.Cancels;
    }

    public int GiveFeedback(uint effect) => Dragging.LooksAsAlways;
}
