using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What a control's holder is told as the control is drawn, and changes of it (NM_CUSTOMDRAW): a list view's item or
/// cell, its colors, or a tree view's, which is the same as far as its colors.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CustomDrawing
{
    public const int Code = -12;

    /// <summary>The stages of a drawing (CDDS_), what its holder asks at one (CDRF_) and an item's states (CDIS_).</summary>
    public const uint Before = 0x1, After = 0x2, Item = 0x10000, Cell = 0x20000;

    public const nint Skips = 0x4, TellsAfter = 0x10, TellsItems = 0x20;

    public const uint Selected = 0x1, Disabled = 0x4, Focused = 0x10;

    public nint From, Id;
    public int Told;
    private readonly int unused;
    public uint Stage;
    public nint Context;
    public Rect Area;
    public nint Spec;
    public uint State;
    public nint Data;
    public uint Color, Back;
    public int Place;
    public uint Kind, Face;
    public int Effect, Phase, Part, StateId;
    public Rect Text;
    public uint Align;

    /// <summary>Tells a control's holder of a stage; what it asks.</summary>
    public static unsafe nint Tell(Window control, ref CustomDrawing drawing, uint stage)
    {
        (drawing.From, drawing.Id, drawing.Told, drawing.Stage) = (control.Handle, control.Id, Code, stage);
        fixed (CustomDrawing* told = &drawing)
        {
            return Desk.Tell(control, Wm.Notify, control.Id, (nint)told);
        }
    }

    /// <summary>A color of a list's or a tree's: one of its own, the system's where it is the default, none where it is clear.</summary>
    public static SKColor? ColorOf(uint reference, int byDefault)
    {
        const uint None = 0xFFFFFFFF, Default = 0xFF000000;
        return reference switch { None => null, Default => SystemColors.Of(byDefault), _ => Contexts.ColorOf(reference) };
    }
}
