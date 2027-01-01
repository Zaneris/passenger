using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

// Windows' structures the answers read and write, each with its own names for its parts.

[StructLayout(LayoutKind.Sequential)]
internal struct Point(int x, int y)
{
    public int X = x, Y = y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct Size(int width, int height)
{
    public int Width = width, Height = height;
}

/// <summary>BLENDFUNCTION: how solid all of a picture is, and whether each of its pixels says so itself.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Blending
{
    public byte Does, Flags, Whole, IsByPixel;
}

[StructLayout(LayoutKind.Sequential)]
internal struct Rect(int left, int top, int right, int bottom)
{
    public int Left = left, Top = top, Right = right, Bottom = bottom;

    public readonly int Width => Right - Left;

    public readonly int Height => Bottom - Top;

    public readonly Rect Offset(int x, int y) => new(Left + x, Top + y, Right + x, Bottom + y);

    public readonly bool Holds(Point point) => point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;

    public static implicit operator SKRectI(Rect area) => new(area.Left, area.Top, area.Right, area.Bottom);

    public static implicit operator SKRect(Rect area) => new(area.Left, area.Top, area.Right, area.Bottom);

    public static implicit operator Rect(SKRectI area) => new(area.Left, area.Top, area.Right, area.Bottom);
}

/// <summary>MSG.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Message
{
    public nint Window;
    public uint Number;
    public nint W, L;
    public uint Time;
    public Point At;
}

/// <summary>WNDCLASSW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClassDescribed
{
    public uint Style;
    public nint Procedure;
    public int ClassExtra, WindowExtra;
    public nint Instance, Icon, Cursor, Background;
    public char* MenuName;
    public char* ClassName;
}

/// <summary>CREATESTRUCTW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct Creating
{
    public nint Parameter, Instance, Menu, Parent;
    public int Height, Width, Y, X;
    public uint Style;
    public char* Name;
    public char* Class;
    public uint ExtendedStyle;
}

/// <summary>WINDOWPOS.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Placing
{
    public nint Window, After;
    public int X, Y, Width, Height;
    public uint Flags;
}

/// <summary>PAINTSTRUCT.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct Painting
{
    public nint Context;
    public int Erase;
    public Rect Area;
    public int Restore, Updates;
    public fixed byte Reserved[32];
}

/// <summary>LOGFONTW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FontDescribed
{
    public const int NameLength = 32;

    public int Height, Width, Escapement, Orientation, Weight;
    public byte Italic, Underline, StrikeOut, CharSet, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
    public fixed char Name[NameLength];

    public static FontDescribed Of(string name, int height, int weight, bool italic)
    {
        FontDescribed font = new() { Height = height, Weight = weight, Italic = italic ? (byte)1 : (byte)0, CharSet = DefaultCharSet };
        name.AsSpan(0, Math.Min(NameLength - 1, name.Length)).CopyTo(new Span<char>(font.Name, NameLength));
        return font;
    }

    private const byte DefaultCharSet = 1;
}

/// <summary>TEXTMETRICW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TextMetrics
{
    public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AverageWidth, MostWidth, Weight, Overhang, AspectX, AspectY;
    public char First, Last, Default, Break;
    public byte Italic, Underlined, StruckOut, PitchAndFamily, CharSet;
}

/// <summary>DRAWITEMSTRUCT.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DrawingItem
{
    public uint Kind, Id, Item, Action, State;
    public nint Window, Context;
    public Rect Area;
    public nint Data;
}

/// <summary>MEASUREITEMSTRUCT.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MeasuringItem
{
    public uint Kind, Id, Item, Width, Height;
    public nint Data;
}

/// <summary>MONITORINFO, and MONITORINFOEXW where its size says so.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct MonitorDescribed
{
    public const int DeviceLength = 32;

    public uint Size;
    public Rect Whole, Work;
    public uint Flags;
    public fixed char Device[DeviceLength];
}

/// <summary>SCROLLINFO.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Scrolling
{
    public uint Size, Asked;
    public int Least, Most;
    public uint Page;
    public int Position, Dragged;
}

/// <summary>WINDOWPLACEMENT.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Placement
{
    public uint Length, Flags, Show;
    public Point Minimized, Maximized;
    public Rect Normal;
}

/// <summary>MINMAXINFO.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SizeLimits
{
    public Point Reserved, MaximizedSize, MaximizedAt, Least, Most;
}

/// <summary>BITMAPINFOHEADER.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BitmapHeader
{
    public const uint Length = 40;

    public uint Size;
    public int Width, Height;
    public ushort Planes, BitCount;
    public uint Compression, SizeImage;
    public int PixelsPerMeterX, PixelsPerMeterY;
    public uint ColorsUsed, ColorsImportant;
}

/// <summary>BITMAP.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BitmapDescribed
{
    public int Type, Width, Height, Stride;
    public ushort Planes, BitsPixel;
    public nint Bits;
}

/// <summary>LOGBRUSH.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BrushDescribed
{
    public uint Style, Color;
    public nint Pattern;
}

/// <summary>LOGPEN, its width a point's first number.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PenDescribed
{
    public uint Style;
    public Point Width;
    public uint Color;
}

/// <summary>NONCLIENTMETRICSW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FrameMetrics
{
    public uint Size;
    public int Border, ScrollWidth, ScrollHeight, CaptionWidth, CaptionHeight;
    public FontDescribed CaptionFont;
    public int SmallCaptionWidth, SmallCaptionHeight;
    public FontDescribed SmallCaptionFont;
    public int MenuWidth, MenuHeight;
    public FontDescribed MenuFont, StatusFont, MessageFont;
    public int PaddedBorder;
}
