using System.Text.Json;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What Windows measures, to the pixel, of the faces Windows Forms draws its own controls in at the sizes it draws them,
/// as the layer carries it (src/Passenger.Win32/Text/Faces.json.gz): each character's width in Latin, Greek and Cyrillic, the
/// pairs TextRenderer draws closer or further apart, and a combo box's height.</summary>
internal static unsafe class Faces
{
    private const int Least = 8, Most = 24;

    private const char First = ' ', Last = '~';

    private static readonly int[][] Ranges = [[0x20, 0x7E], [0xA0, 0x24F], [0x370, 0x3FF], [0x400, 0x4FF]];

    /// <summary>The measurements, as JSON on one line.</summary>
    public static string Asked()
    {
        nint hdc = CreateCompatibleDC(0);
        using Form host = new();
        _ = host.Handle;
        List<object> faces = [];
        foreach (string name in (string[])["Segoe UI", "Microsoft Sans Serif", "Tahoma"])
        {
            foreach (FontStyle style in (FontStyle[])[FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic])
            {
                for (int pixels = Least; pixels <= Most; pixels++)
                {
                    using Font font = new(name, pixels, style, GraphicsUnit.Pixel);
                    TEXTMETRICW metrics = Metrics.At(hdc, name, style, pixels, () => Metrics.Measured(hdc));
                    int[] advances = [.. Ranges.SelectMany(range => Metrics.At(hdc, name, style, pixels, () => Widths(hdc, range[0], range[1])))];
                    faces.Add(new
                    {
                        face = name, pixels, style = style.ToString(), height = metrics.Height, ascent = metrics.Ascent, descent = metrics.Descent, internalLeading = metrics.InternalLeading,
                        externalLeading = metrics.ExternalLeading, averageWidth = metrics.AverageWidth, comboHeight = Combo(host, font, ComboBoxStyle.DropDown),
                        comboListHeight = Combo(host, font, ComboBoxStyle.DropDownList), advances, kerning = Kerned(font, advances),
                    });
                }
            }
        }
        DeleteDC(hdc);
        return JsonSerializer.Serialize(new { ranges = Ranges, faces });
    }

    private static int[] Widths(nint hdc, int first, int last)
    {
        int[] widths = new int[last - first + 1];
        fixed (int* into = widths)
        {
            GetCharWidth32W(hdc, (uint)first, (uint)last, into);
        }
        return widths;
    }

    /// <summary>Each pair of printable characters TextRenderer measures otherwise than their widths: the two, and by how much.</summary>
    private static List<int[]> Kerned(Font font, int[] advances)
    {
        List<int[]> pairs = [];
        for (int first = First; first <= Last; first++)
        {
            for (int second = First; second <= Last; second++)
            {
                int width = TextRenderer.MeasureText(string.Concat((char)first, (char)second), font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                if (width - advances[first - First] - advances[second - First] is var kerned and not 0)
                {
                    pairs.Add([first, second, kerned]);
                }
            }
        }
        return pairs;
    }

    private static int Combo(Form host, Font font, ComboBoxStyle style)
    {
        using ComboBox combo = new() { Font = font, DropDownStyle = style };
        host.Controls.Add(combo);
        _ = combo.Handle;
        int height = combo.Height;
        host.Controls.Remove(combo);
        return height;
    }
}
