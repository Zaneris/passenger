using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>Lines a pixel of a Windows Forms app's wide on screens of every scale: what lies on each side of one is painted up to it.</summary>
public unsafe class ThinLinesTests
{
    private const int Side = 24;

    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    [InlineData(3f)]
    public void Nothing_is_seen_through_between_a_line_and_what_is_filled_beside_it(float scale)
    {
        foreach (string by in new[] { "GDI", "GDI+" })
        {
            // At odd and at even places, as they fall otherwise between the screen's pixels.
            foreach (int at in new[] { 7, 8, 9, 10 })
            {
                foreach (bool fillsByPlus in new[] { false, true })
                {
                    Assert.True(Clear(scale, context => Across(context, by, at), at, fillsByPlus) == 0, $"with {by} at {scale}, filled by {(fillsByPlus ? "GDI+" : "GDI")}, something is seen through beside the lines at {at}: the desktop shows between a grid's cells");
                }
            }
        }
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    [InlineData(3f)]
    public void A_frame_leaves_nothing_clear_between_it_and_what_it_holds(float scale)
    {
        const int Edge = 5, Wide = 11;
        using Surface surface = Surface.Of(Side, Side, scale, opaque: false);
        DeviceContext held = new(surface, 0, 0, null);
        nint context = Handles.Add(held);
        nint pen, graphics;
        PenCalls.GdipCreatePen1(0xFF000000, 1, 0, &pen);
        GraphicsCalls.GdipCreateFromHDC(context, &graphics);
        DrawingCalls.GdipDrawRectangleI(graphics, pen, Edge, Edge, Wide - 1, Wide - 1);
        held.Fill(new Rect(0, 0, Side, Edge), SKColors.White);
        held.Fill(new Rect(0, Edge + Wide, Side, Side), SKColors.White);
        held.Fill(new Rect(0, Edge, Edge, Edge + Wide), SKColors.White);
        held.Fill(new Rect(Edge + Wide, Edge, Side, Edge + Wide), SKColors.White);
        held.Fill(new Rect(Edge + 1, Edge + 1, Edge + Wide - 1, Edge + Wide - 1), SKColors.Blue);
        Assert.True(surface.Bitmap.Pixels.All(pixel => pixel.Alpha == byte.MaxValue), $"at {scale} something is seen through at a frame's edge");
    }

    /// <summary>How many of the screen's pixels stay clear where all is filled but the lines, which are drawn.</summary>
    private static int Clear(float scale, Action<nint> draws, int at, bool byPlus)
    {
        using Surface surface = Surface.Of(Side, Side, scale, opaque: false);
        DeviceContext held = new(surface, 0, 0, null);
        nint context = Handles.Add(held);
        draws(context);
        nint brush, graphics;
        BrushCalls.GdipCreateSolidFill(0xFFFFFFFF, &brush);
        GraphicsCalls.GdipCreateFromHDC(context, &graphics);
        foreach (Rect cell in new Rect[] { new(0, 0, at, at), new(at + 1, 0, Side, at), new(0, at + 1, at, Side), new(at + 1, at + 1, Side, Side) })
        {
            if (byPlus)
            {
                DrawingCalls.GdipFillRectangleI(graphics, brush, cell.Left, cell.Top, cell.Width, cell.Height);
            }
            else
            {
                held.Fill(cell, SKColors.White);
            }
        }
        return surface.Bitmap.Pixels.Count(pixel => pixel.Alpha == 0);
    }

    /// <summary>One line across and one down, through the same place.</summary>
    private static void Across(nint context, string by, int at)
    {
        if (by == "GDI")
        {
            Contexts.SelectObject(context, Contexts.CreatePen(0, 1, 0));
            Drawing.MoveToEx(context, 0, at, null);
            Drawing.LineTo(context, Side, at);
            Drawing.MoveToEx(context, at, 0, null);
            Drawing.LineTo(context, at, Side);
            return;
        }
        nint pen, graphics;
        PenCalls.GdipCreatePen1(0xFF000000, 1, 0, &pen);
        GraphicsCalls.GdipCreateFromHDC(context, &graphics);
        DrawingCalls.GdipDrawLineI(graphics, pen, 0, at, Side - 1, at);
        DrawingCalls.GdipDrawLineI(graphics, pen, at, 0, at, Side - 1);
    }
}
