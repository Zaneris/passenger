using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Windows' own colors (GetSysColor), as its light theme gives them, and a brush of each the system keeps.</summary>
internal static class SystemColors
{
    private static readonly uint[] Given =
    [
        0xC8C8C8, 0x000000, 0x99B4D1, 0xBFCDDB, 0xF0F0F0, 0xFFFFFF, 0x646464, 0x000000, 0x000000, 0x000000, 0xB4B4B4, 0xF4F7FC, 0xABABAB, 0x0078D4, 0xFFFFFF, 0xF0F0F0,
        0xA0A0A0, 0x6D6D6D, 0x000000, 0x000000, 0xFFFFFF, 0x696969, 0xE3E3E3, 0x000000, 0xFFFFE1, 0xF0F0F0, 0x0066CC, 0xB9D1EA, 0xD7E4F2, 0x0078D4, 0xF0F0F0,
    ];

    private static readonly nint[] Brushes = [.. Enumerable.Range(0, Given.Length).Select(index => Handles.Add(new GdiBrush(Of(index)) { IsStock = true }))];

    public static SKColor Of(int index) => index >= 0 && index < Given.Length ? new SKColor(0xFF000000 | Given[index]) : SKColors.Black;

    public static nint Brush(int index) => index >= 0 && index < Brushes.Length ? Brushes[index] : 0;

    /// <summary>The brush a handle names: one of the program's, or a system color's number and one.</summary>
    public static GdiBrush? BrushOf(nint handle) => Handles.Of<GdiBrush>(handle is > 0 and <= 31 ? Brush((int)handle - 1) : handle);
}
