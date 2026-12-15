// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Control.cs (GetScaledBounds, ScaleControl, ScaleSize).
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>How much a form scales as its code ends (its AutoScaleFactor, across and down), and what that makes of a control's
/// place, size, padding and least and most sizes: each rounded to the nearest whole pixel, a window's border kept as it is,
/// a side a control fixes kept, a place and a size of nothing left alone. What an edit made on the drawing comes to in the
/// code's units, which the form is written in whatever it is drawn at, is <see cref="FormUnits"/>'.</summary>
public readonly record struct FormScale(float Width, float Height)
{
    public static FormScale None => new(1F, 1F);

    /// <summary>A place in its holder.</summary>
    public (int X, int Y) At((int X, int Y) at) => (By(at.X, Width), By(at.Y, Height));

    /// <summary>A size, its border (what its window adds round its client area) kept, and a side it fixes kept.</summary>
    public (int Width, int Height) Size((int Width, int Height) size, (int Width, int Height) border, bool fixedWidth, bool fixedHeight) =>
        (fixedWidth ? size.Width : By(size.Width - border.Width, Width) + border.Width, fixedHeight ? size.Height : By(size.Height - border.Height, Height) + border.Height);

    /// <summary>A least or most size: none left as none; else its border kept, the rest no less than nothing, scaled where
    /// its side is not fixed.</summary>
    public (int Width, int Height) Bound((int Width, int Height) bound, (int Width, int Height) border, bool fixedWidth, bool fixedHeight)
    {
        if (bound == (0, 0))
        {
            return bound;
        }
        (int width, int height) = (Math.Max(bound.Width - border.Width, 0), Math.Max(bound.Height - border.Height, 0));
        return ((fixedWidth ? width : By(width, Width)) + border.Width, (fixedHeight ? height : By(height, Height)) + border.Height);
    }

    /// <summary>Padding's sides (left, top, right, bottom), each scaled only across or down a way the form scales.</summary>
    public int[] Sides(int[] sides) =>
    [
        Width != 1F ? By(sides[0], Width) : sides[0], Height != 1F ? By(sides[1], Height) : sides[1],
        Width != 1F ? By(sides[2], Width) : sides[2], Height != 1F ? By(sides[3], Height) : sides[3],
    ];

    /// <summary>A design's root's client area, its frame on the design surface standing round it, its border kept.</summary>
    public (int Width, int Height) Client((int Width, int Height) client, (int Width, int Height) frame, (int Width, int Height) border)
    {
        (int width, int height) = Size((client.Width + frame.Width, client.Height + frame.Height), border, fixedWidth: false, fixedHeight: false);
        return (width - frame.Width, height - frame.Height);
    }

    /// <summary>The scale a reply says the form was drawn at; none for none.</summary>
    public static FormScale Of(float[]? scale) => scale is [var across, var down] && across > 0 && down > 0 ? new FormScale(across, down) : None;

    private static int By(int value, float factor) => (int)Math.Round(value * factor);
}
