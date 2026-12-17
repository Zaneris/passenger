using System.Text;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What Windows measures of its own faces, which the layer carries where a system has none of them
/// (src/Passenger.Win32/Text/Metrics.txt.gz): a line for each face and style, its design's sizes, its heights at each size in
/// pixels, its characters' widths in its design's units, and those in whole pixels at the sizes forms are written in.</summary>
internal static unsafe class Metrics
{
    private const int Least = 8, Most = 72, MostMeasured = 24;

    private const char First = ' ', Last = 'ÿ', LastPlain = '~';

    private static readonly string[] Families =
    [
        "Segoe UI", "Segoe UI Light", "Segoe UI Semilight", "Segoe UI Semibold", "Segoe UI Black", "Microsoft Sans Serif", "Tahoma", "Arial", "Arial Black", "Arial Narrow", "Bahnschrift", "Calibri", "Calibri Light", "Cambria",
        "Candara", "Century Gothic", "Comic Sans MS", "Consolas", "Constantia", "Corbel", "Courier New", "Franklin Gothic Medium", "Gadugi", "Georgia", "Impact", "Lucida Console", "Lucida Sans Unicode", "MS Gothic", "Palatino Linotype",
        "Sylfaen", "Symbol", "Times New Roman", "Trebuchet MS", "Verdana", "Cascadia Code", "Cascadia Mono",
    ];

    public static void Ask()
    {
        HashSet<string> installed = new(FontFamily.Families.Select(family => family.Name), StringComparer.OrdinalIgnoreCase);
        nint hdc = CreateCompatibleDC(0);
        foreach (string name in Families.Where(installed.Contains))
        {
            using FontFamily family = new(name);
            foreach (FontStyle style in (FontStyle[])[FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic])
            {
                if (!family.IsStyleAvailable(style))
                {
                    continue;
                }
                int em = family.GetEmHeight(style);
                StringBuilder told = new();
                told.Append(em).Append(',').Append(family.GetCellAscent(style)).Append(',').Append(family.GetCellDescent(style)).Append(',').Append(family.GetLineSpacing(style)).Append('|');
                for (int pixels = Least; pixels <= Most; pixels++)
                {
                    TEXTMETRICW metrics = At(hdc, name, style, pixels, () => Measured(hdc));
                    told.Append(metrics.Ascent).Append(',').Append(metrics.Descent).Append(',').Append(metrics.InternalLeading).Append(',').Append(metrics.ExternalLeading).Append(',').Append(metrics.AverageWidth).Append(pixels == Most ? '|' : ' ');
                }
                told.AppendJoin(',', At(hdc, name, style, em, () => Widths(hdc, Last))).Append('|');
                for (int pixels = Least; pixels <= MostMeasured; pixels++)
                {
                    told.AppendJoin(',', At(hdc, name, style, pixels, () => Widths(hdc, LastPlain))).Append(pixels == MostMeasured ? "" : " ");
                }
                Program.Tell($"{name}|{(int)style}", told);
            }
        }
        DeleteDC(hdc);
    }

    private static T At<T>(nint hdc, string name, FontStyle style, int pixels, Func<T> ask)
    {
        const int Plain = 400, Heavy = 700;
        nint font = CreateFontW(-pixels, 0, 0, 0, (style & FontStyle.Bold) != 0 ? Heavy : Plain, (style & FontStyle.Italic) != 0 ? 1u : 0, 0, 0, 1, 0, 0, 0, 0, name);
        nint before = SelectObject(hdc, font);
        T told = ask();
        SelectObject(hdc, before);
        DeleteObject(font);
        return told;
    }

    private static TEXTMETRICW Measured(nint hdc)
    {
        TEXTMETRICW metrics;
        GetTextMetricsW(hdc, &metrics);
        return metrics;
    }

    private static int[] Widths(nint hdc, char last)
    {
        int[] widths = new int[last - First + 1];
        fixed (int* into = widths)
        {
            GetCharWidth32W(hdc, First, last, into);
        }
        return widths;
    }
}
