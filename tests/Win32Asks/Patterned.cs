using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>What a brush of two colors turns over and fills, as bars that are dragged are drawn: its colors are those of the text and its ground then, and it begins where the context says.</summary>
internal static partial class Patterned
{
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateBitmap(int width, int height, uint planes, uint bits, [In] ushort[]? rows);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint context);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteDC(nint context);

    [LibraryImport("gdi32.dll")]
    private static partial uint GetPixel(nint context, int x, int y);

    [LibraryImport("gdi32.dll")]
    private static partial uint SetPixel(nint context, int x, int y, uint color);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreatePatternBrush(nint bitmap);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint context, nint chosen);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint made);

    [LibraryImport("gdi32.dll")]
    private static partial int PatBlt(nint context, int x, int y, int width, int height, uint operation);

    [LibraryImport("gdi32.dll")]
    private static partial uint SetTextColor(nint context, uint color);

    [LibraryImport("gdi32.dll")]
    private static partial uint SetBkColor(nint context, uint color);

    [LibraryImport("gdi32.dll")]
    private static partial int SetBrushOrgEx(nint context, int x, int y, nint before);

    public static void Ask()
    {
        foreach ((string name, uint operation) in new[] { ("PATINVERT", 0x5A0049u), ("PATCOPY", 0xF00021u) })
        {
            foreach ((string colors, uint text, uint ground) in new[] { ("black on white", 0u, 0xFFFFFFu), ("red on blue", 0xFFu, 0xFF0000u) })
            {
                foreach ((int x, int y) in new[] { (0, 0), (3, 2) })
                {
                    nint context = CreateCompatibleDC(0), onto = CreateBitmap(20, 10, 1, 32, null), before = SelectObject(context, onto);
                    nint pattern = CreateBitmap(8, 8, 1, 1, [0x55, 0xAA, 0x55, 0xAA, 0x0F, 0xF0, 0xFF, 0x00]), brush = CreatePatternBrush(pattern);
                    SetPixels(context, 0x3264C8);
                    nint was = SelectObject(context, brush);
                    SetTextColor(context, text);
                    SetBkColor(context, ground);
                    SetBrushOrgEx(context, x, y, 0);
                    PatBlt(context, 2, 1, 16, 8, operation);
                    string shown = string.Join('/', Enumerable.Range(0, 10).Select(row => string.Concat(Enumerable.Range(0, 20).Select(at => Letter(ColorTranslator.FromWin32((int)GetPixel(context, at, row)))))));
                    PatBlt(context, 2, 1, 16, 8, operation);
                    shown += Enumerable.Range(0, 200).All(at => GetPixel(context, at % 20, at / 20) == 0x3264C8) ? ", and as before by the second" : string.Empty;
                    SelectObject(context, was);
                    SelectObject(context, before);
                    DeleteObject(brush);
                    DeleteObject(pattern);
                    DeleteObject(onto);
                    DeleteDC(context);
                    Program.Tell($"{name} by a pattern of {colors}, from {x},{y}", $"{shown} {string.Join(' ', Seen)}");
                    Seen.Clear();
                }
            }
        }
    }

    private static void SetPixels(nint context, uint color)
    {
        for (int at = 0; at < 200; at++)
        {
            SetPixel(context, at % 20, at / 20, color);
        }
    }

    private static readonly List<string> Seen = [];

    /// <summary>A letter for each color, as they come.</summary>
    private static char Letter(Color color)
    {
        string named = $"{color.R:X2}{color.G:X2}{color.B:X2}";
        if (!Seen.Contains(named))
        {
            Seen.Add(named);
        }
        return (char)('a' + Seen.IndexOf(named));
    }
}
