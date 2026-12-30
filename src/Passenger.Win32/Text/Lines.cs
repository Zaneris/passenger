using System.Text;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>DrawText's format flags (DT_).</summary>
internal static class TextFormat
{
    public const uint Center = 0x1, Right = 0x2, VerticalCenter = 0x4, Bottom = 0x8, WordBreak = 0x10, SingleLine = 0x20, ExpandTabs = 0x40, TabStop = 0x80, NoClip = 0x100, ExternalLeading = 0x200, FromRight = 0x20000,
        CalculateOnly = 0x400, NoPrefix = 0x800, EditControl = 0x2000, PathEllipsis = 0x4000, EndEllipsis = 0x8000, WordEllipsis = 0x40000, HidePrefix = 0x100000, PrefixOnly = 0x200000;
}

/// <summary>Text as DrawText lays it out in a rectangle: its lines broken and cut as its format asks, each at its place.</summary>
internal sealed class Lines
{
    private const string Dots = "...";

    private readonly Face face;
    private readonly uint format;
    private readonly Rect area;
    private readonly int left;
    private readonly int right;
    private readonly int spacing;
    private readonly List<Line> lines = [];

    private readonly record struct Line(string Text, int Width, int Mnemonic);

    /// <summary>Lays a text out, its margins in pixels and its tabs so many characters apart (DRAWTEXTPARAMS).</summary>
    public Lines(Face face, string text, Rect area, uint format, int left = 0, int right = 0, int tab = 0)
    {
        const int Tab = 8;
        this.face = face;
        this.format = format;
        this.area = area;
        this.left = left;
        this.right = right;
        spacing = face.Height + (Asks(TextFormat.ExternalLeading) ? face.ExternalLeading : 0);
        int room = Math.Max(0, area.Width - left - right);
        if (Asks(TextFormat.WordBreak) && Asks(TextFormat.CalculateOnly) && !Asks(TextFormat.EditControl))
        {
            // The rectangle asked for grows to the longest word first, and the lines break by that.
            room = Math.Max(room, (Asks(TextFormat.NoPrefix) ? text : WithoutPrefix(text).Text).Split(' ', '\r', '\n').Max(word => face.Width(word, kerned: true)));
        }
        foreach (string each in Asks(TextFormat.SingleLine) ? [text.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal)] : text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None))
        {
            (string shown, int mnemonic) = Asks(TextFormat.NoPrefix) ? (each, -1) : WithoutPrefix(each);
            shown = Asks(TextFormat.ExpandTabs) ? Expanded(shown, tab == 0 ? Tab : tab) : shown;
            if (Asks(TextFormat.WordBreak) && !Asks(TextFormat.SingleLine))
            {
                Break(shown, room, mnemonic);
                continue;
            }
            int width = face.Width(shown, kerned: true);
            if (width > room && (format & (TextFormat.EndEllipsis | TextFormat.WordEllipsis | TextFormat.PathEllipsis)) != 0)
            {
                shown = Asks(TextFormat.PathEllipsis) ? CutPath(shown, room) : Cut(shown, room);
                width = face.Width(shown, kerned: true);
            }
            lines.Add(new Line(shown, width, mnemonic < shown.Length ? mnemonic : -1));
        }
        if (Asks(TextFormat.WordBreak) && (format & (TextFormat.EndEllipsis | TextFormat.WordEllipsis)) != 0 && !Asks(TextFormat.CalculateOnly))
        {
            Shorten(room);
        }
    }

    /// <summary>Leaves the lines that show, an edit box's only whole, the last of them cut with dots for those after it.</summary>
    private void Shorten(int room)
    {
        int fit = Math.Max(1, (area.Height + (Asks(TextFormat.EditControl) ? 0 : spacing - 1)) / Math.Max(1, spacing));
        if (lines.Count > fit)
        {
            string last = Cut(string.Join(' ', lines.Skip(fit - 1).Select(line => line.Text)), room);
            int mnemonic = lines[fit - 1].Mnemonic;
            lines.RemoveRange(fit - 1, lines.Count - fit + 1);
            lines.Add(new Line(last, face.Width(last, kerned: true), mnemonic));
        }
    }

    private bool Asks(uint flag) => (format & flag) != 0;

    public int Height => lines.Count * spacing;

    /// <summary>Where its first line begins: at the top, or a single line in the middle or at the bottom.</summary>
    private int Top => !Asks(TextFormat.SingleLine) ? area.Top : Asks(TextFormat.VerticalCenter) ? area.Top + ((area.Height - Height) / 2) : Asks(TextFormat.Bottom) ? area.Bottom - Height : area.Top;

    /// <summary>What DrawText answers: its height, or from the rectangle's top to the text's end where it stands lower.</summary>
    public int Answer => Asks(TextFormat.SingleLine) && (format & (TextFormat.VerticalCenter | TextFormat.Bottom)) != 0 ? Top + Height - area.Top : Height;

    /// <summary>The rectangle DT_CALCRECT gives: as wide as the widest line with its margins, as high as its lines.</summary>
    public Rect Bounds
    {
        get
        {
            int width = lines.Count == 0 ? 0 : lines.Max(line => line.Width) + left + right;
            int from = Asks(TextFormat.Right) ? area.Right - width : area.Left;
            return new Rect(from, area.Top, from + width, area.Top + Height);
        }
    }

    /// <summary>How wide its widest line's words are, the space it broke at left out.</summary>
    public int WordsWidth => WidestOf(kerned: true);

    /// <summary>How wide its longest line is, letters drawn closer to one another counted so or as wide as each is alone.</summary>
    public int WidestOf(bool kerned) => lines.Count == 0 ? 0 : lines.Max(line => face.Width(line.Text, kerned));

    public void Draw(DeviceContext context)
    {
        using SKPaint paint = new() { Color = context.State.TextColor, IsAntialias = true };
        int y = Top;
        context.Draw(canvas =>
        {
            if (!Asks(TextFormat.NoClip))
            {
                canvas.ClipRect(area);
            }
            foreach (Line line in lines)
            {
                int room = area.Width - left - right;
                int x = area.Left + left + (Asks(TextFormat.Center) ? (room - face.Width(line.Text, kerned: true)) / 2 : Asks(TextFormat.Right) ? room - line.Width : 0);
                if (context.State.BackMode == DeviceContextState.Opaque)
                {
                    using SKPaint back = new() { Color = context.State.BackColor };
                    canvas.DrawRect(new SKRect(x, y, x + line.Width, y + face.Height), back);
                }
                if (!Asks(TextFormat.PrefixOnly))
                {
                    face.Draw(canvas, line.Text, x, y + face.Ascent, paint, kerned: true, TextCalls.Edging(context), Asks(TextFormat.FromRight));
                    context.Font.Rule(canvas, x, face.Width(line.Text, kerned: true), y + face.Ascent, paint);
                }
                if (line.Mnemonic >= 0 && !Asks(TextFormat.HidePrefix))
                {
                    int from = x + face.Width(line.Text.AsSpan(0, line.Mnemonic), kerned: true);
                    paint.IsAntialias = false;
                    canvas.DrawRect(new SKRect(from, y + face.Ascent + 1, from + face.Advance(line.Text[line.Mnemonic]) - 1, y + face.Ascent + 2), paint);
                    paint.IsAntialias = true;
                }
                y += spacing;
            }
        });
    }

    /// <summary>A line broken where a word would pass the room, each piece but the last as wide as with the space it broke at; a word
    /// wider than the room runs past it, unless the format is an edit box's, which breaks inside it.</summary>
    private void Break(string line, int room, int mnemonic)
    {
        int start = 0;
        while (true)
        {
            int end = start;
            int space = -1;
            while (end < line.Length && face.Width(line.AsSpan(start, end - start + 1), kerned: true) <= room)
            {
                space = line[end] == ' ' ? end : space;
                end++;
            }
            if (end >= line.Length)
            {
                Add(line[start..], 0);
                return;
            }
            space = line[end] == ' ' ? end : space;
            if (space < 0 && Asks(TextFormat.EditControl))
            {
                end = Math.Max(end, start + 1);
                Add(line[start..end], 0);
                start = end;
                continue;
            }
            space = space < 0 ? line.IndexOf(' ', end) : space;
            if (space < 0)
            {
                Add(line[start..], 0);
                return;
            }
            // The space it broke at counts as far as there is room for it.
            Add(line[start..space], Math.Clamp(room - face.Width(line.AsSpan(start, space - start), kerned: true), 0, face.Advance(' ')));
            start = space + 1;
        }

        void Add(string text, int trailing) =>
            lines.Add(new Line(text, face.Width(text, kerned: true) + trailing, mnemonic >= start && mnemonic < start + text.Length ? mnemonic - start : -1));
    }

    private string Cut(string text, int room)
    {
        int dots = face.Width(Dots, kerned: true);
        int length = text.Length;
        while (length > 0 && face.Width(text.AsSpan(0, length), kerned: true) + dots > room)
        {
            length--;
        }
        return string.Concat(text.AsSpan(0, Math.Max(length, 1)), Dots);
    }

    /// <summary>A path cut in its middle, its last name kept after the dots.</summary>
    private string CutPath(string text, int room)
    {
        int name = text.LastIndexOf('\\');
        if (name <= 0)
        {
            return Cut(text, room);
        }
        string last = text[name..];
        int from = name;
        while (from > 0 && face.Width(string.Concat(text.AsSpan(0, from), Dots, last), kerned: true) > room)
        {
            from--;
        }
        return string.Concat(text.AsSpan(0, from), Dots, last);
    }

    /// <summary>Each tab as the spaces to the next stop, so many characters apart.</summary>
    private static string Expanded(string text, int every)
    {
        if (!text.Contains('\t', StringComparison.Ordinal))
        {
            return text;
        }
        StringBuilder expanded = new();
        foreach (char character in text)
        {
            _ = character == '\t' ? expanded.Append(' ', every - (expanded.Length % every)) : expanded.Append(character);
        }
        return expanded.ToString();
    }

    /// <summary>A text less the ampersands marking a mnemonic, and where the last one marked stands; two are one shown.</summary>
    private static (string Text, int Mnemonic) WithoutPrefix(string text)
    {
        if (!text.Contains('&', StringComparison.Ordinal))
        {
            return (text, -1);
        }
        StringBuilder shown = new();
        int mnemonic = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '&')
            {
                if (++i >= text.Length)
                {
                    break;
                }
                mnemonic = text[i] == '&' ? mnemonic : shown.Length;
            }
            shown.Append(text[i]);
        }
        return (shown.ToString(), mnemonic);
    }
}
