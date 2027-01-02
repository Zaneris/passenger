using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>gdi32's and user32's text: measured, and drawn in a device context's font and colors.</summary>
[Answers]
internal static unsafe class TextCalls
{
    /// <summary>How a font's text takes its edges: in subpixels where it lies on what is shown, unless the font asks otherwise.</summary>
    internal static SKFontEdging Edging(DeviceContext context)
    {
        const int NotAntialiased = 3, Antialiased = 4;
        return context.Font.Described.Quality switch
        {
            NotAntialiased => SKFontEdging.Alias,
            Antialiased => SKFontEdging.Antialias,
            _ => context.Surface.IsOpaque && !context.Surface.IsBottomUp ? SKFontEdging.SubpixelAntialias : SKFontEdging.Antialias,
        };
    }

    internal static TextMetrics MetricsOf(Face face)
    {
        const byte VariablePitch = 1, Vector = 2, TrueType = 4, Swiss = 0x20;
        return new TextMetrics
        {
            Height = face.Height, Ascent = face.Ascent, Descent = face.Descent, InternalLeading = face.InternalLeading, ExternalLeading = face.ExternalLeading, AverageWidth = face.AverageWidth,
            MostWidth = face.MostWidth, Weight = face.IsBold ? 700 : 400, AspectX = 96, AspectY = 96, First = ' ', Last = '￼', Default = '\u001F', Break = ' ', Italic = face.IsItalic ? (byte)1 : (byte)0,
            PitchAndFamily = (byte)(Vector | TrueType | Swiss | (face.Font.Typeface.IsFixedPitch ? 0 : VariablePitch)),
        };
    }

    public static int GetTextMetricsW(nint context, TextMetrics* into)
    {
        if (DeviceContext.Of(context) is not { } held)
        {
            return 0;
        }
        *into = MetricsOf(held.Font.Face);
        return 1;
    }

    public static int GetTextExtentPoint32W(nint context, char* text, int count, Size* into)
    {
        if (DeviceContext.Of(context) is not { Font.Face: { } face })
        {
            return 0;
        }
        *into = new Size(face.Width(new ReadOnlySpan<char>(text, count), kerned: false), face.Height);
        return 1;
    }

    /// <summary>A run's size, each character's end within it, and how many fit in a width.</summary>
    public static int GetTextExtentExPointW(nint context, char* text, int count, int most, int* fit, int* ends, Size* into)
    {
        if (DeviceContext.Of(context) is not { Font.Face: { } face })
        {
            return 0;
        }
        int width = 0;
        int fits = 0;
        for (int i = 0; i < count; i++)
        {
            width += face.Advance(text[i]);
            fits = width <= most ? i + 1 : fits;
            if (ends != null)
            {
                ends[i] = width;
            }
        }
        if (fit != null)
        {
            *fit = fits;
        }
        *into = new Size(width, face.Height);
        return 1;
    }

    public static int TextOutW(nint context, int x, int y, char* text, int count) => ExtTextOutW(context, x, y, 0, null, text, (uint)count, null);

    /// <summary>A run drawn from a reference point as the context's alignment takes it (SetTextAlign), its ground behind it where the
    /// context or the options ask, cut to a rectangle where they do.</summary>
    public static int ExtTextOutW(nint context, int x, int y, uint options, Rect* area, char* text, uint count, int* advances)
    {
        const uint Opaque = 2, Clipped = 4, InPairs = 0x2000, OptionFromRight = 0x80, Right = 2, Center = 6, Bottom = 8, Baseline = 24, AlignFromRight = 0x100;
        if (DeviceContext.Of(context) is not { State: { } state, Font.Face: { } face } held)
        {
            return 0;
        }
        string run = new(text, 0, (int)count);
        // The program's own distances from each character to the next, in pairs where it gives those down too.
        int step = (options & InPairs) != 0 ? 2 : 1, width = 0;
        for (int i = 0; advances != null && i < run.Length; i++)
        {
            width += advances[i * step];
        }
        width = advances == null ? face.Width(run, kerned: false) : width;
        int left = (state.Align & Center) switch { Center => x - (width / 2), Right => x - width, _ => x };
        int top = (state.Align & Baseline) switch { Baseline => y - face.Ascent, Bottom => y - face.Height, _ => y };
        if ((options & Opaque) != 0 && area != null)
        {
            held.Fill(*area, state.BackColor);
        }
        else if (state.BackMode == DeviceContextState.Opaque && count > 0)
        {
            held.Fill(new Rect(left, top, left + width, top + face.Height), state.BackColor);
        }
        using SKPaint paint = new() { Color = state.TextColor, IsAntialias = true };
        Rect? cut = (options & Clipped) != 0 && area != null ? *area : null;
        held.Draw(canvas =>
        {
            if (cut is { } within)
            {
                canvas.ClipRect(within);
            }
            (int x, int y) = (left, top + face.Ascent);
            for (int i = 0, length; i < run.Length; i += length)
            {
                // Each by itself where it is given its place, a pair of halves together.
                length = advances == null ? run.Length : char.IsHighSurrogate(run[i]) && i + 1 < run.Length ? 2 : 1;
                face.Draw(canvas, run.AsSpan(i, length), x, y, paint, kerned: false, Edging(held), (options & OptionFromRight) != 0 || (state.Align & AlignFromRight) != 0);
                for (int j = i; advances != null && j < i + length; j++)
                {
                    (x, y) = (x + advances[j * step], y - (step == 2 ? advances[(j * step) + 1] : 0));
                }
            }
            held.Font.Rule(canvas, left, width, top + face.Ascent, paint);
        });
        return 1;
    }

    /// <summary>DrawText, which is told in the format's second byte how many characters a tab takes, where that is asked for.</summary>
    public static int DrawTextW(nint context, char* text, int count, Rect* area, uint format)
    {
        const uint Lengths = 0xFF00;
        if ((format & TextFormat.TabStop) == 0)
        {
            return DrawTextExW(context, text, count, area, format, null);
        }
        int* parameters = stackalloc int[] { 5 * sizeof(int), (int)((format & Lengths) >> 8), 0, 0, 0 };
        return DrawTextExW(context, text, count, area, format & ~Lengths, parameters);
    }

    /// <summary>DrawText as a library names it with no letter, its text .NET's own there: UTF-8.</summary>
    public static int DrawText(nint context, byte* text, int count, Rect* area, uint format)
    {
        string read = count < 0 ? Marshal.PtrToStringUTF8((nint)text) ?? string.Empty : System.Text.Encoding.UTF8.GetString(text, count);
        return DeviceContext.Of(context) is { } held ? Lay(held, read, ref *area, format) : 0;
    }

    /// <summary>DrawTextEx, its parameters a size, a tab's length, the left and right margins, and how much was drawn.</summary>
    public static int DrawTextExW(nint context, char* text, int count, Rect* area, uint format, int* parameters)
    {
        const int Tab = 1, Left = 2, Right = 3, Drawn = 4;
        if (DeviceContext.Of(context) is not { } held)
        {
            return 0;
        }
        string read = count < 0 ? new string(text) : new string(text, 0, count);
        if (parameters == null)
        {
            return Lay(held, read, ref *area, format);
        }
        parameters[Drawn] = read.Length;
        // How long a tab is counts only where the format says that it is told.
        return Lay(held, read, ref *area, format, parameters[Left], parameters[Right], (format & TextFormat.TabStop) == 0 ? 0 : parameters[Tab]);
    }

    /// <summary>A text laid out in a rectangle, and drawn there or the rectangle set to what it takes.</summary>
    internal static int Lay(DeviceContext context, string text, ref Rect area, uint format, int left = 0, int right = 0, int tab = 0)
    {
        Lines lines = new(context.Font.Face, text, area, format, left, right, tab);
        if ((format & TextFormat.CalculateOnly) != 0)
        {
            area = lines.Bounds;
        }
        else
        {
            lines.Draw(context);
        }
        return lines.Answer;
    }

    /// <summary>A font in memory made the program's own; how many faces it holds.</summary>
    public static nint AddFontMemResourceEx(byte* font, uint size, nint reserved, uint* count)
    {
        using SKData data = SKData.CreateCopy((nint)font, size);
        SKTypeface? typeface = SKTypeface.FromData(data);
        *count = typeface is null ? 0u : 1;
        if (typeface is null)
        {
            return 0;
        }
        Typefaces.Add(typeface);
        return Handles.Add(typeface);
    }
}
