using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.Win32;

/// <summary>A rich edit box's text handed over in pieces through a caller's call (EDITSTREAM), and the words of one written as
/// rich text (RTF).</summary>
internal static unsafe class RichStream
{
    /// <summary>The formats asked (SF_): rich text, and text in two bytes a character.</summary>
    private const int Rich = 2, Unicode = 0x10;

    private const int Piece = 4096;

    private const string Opening = "{\\rtf";

    /// <summary>A caller's cookie, the failure told it, and its call, packed to four bytes.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Stream
    {
        public nint Cookie;
        public uint Failure;
        public delegate* unmanaged<nint, byte*, int, int*, uint> Call;
    }

    public static string Read(nint from, int format)
    {
        Stream* stream = (Stream*)from;
        using MemoryStream all = new();
        byte[] piece = new byte[Piece];
        while (true)
        {
            int got = 0;
            fixed (byte* into = piece)
            {
                stream->Failure = stream->Call(stream->Cookie, into, piece.Length, &got);
            }
            if (stream->Failure != 0 || got <= 0)
            {
                break;
            }
            all.Write(piece, 0, got);
        }
        string text = EncodingOf(format).GetString(all.ToArray());
        return (format & Rich) != 0 && text.StartsWith(Opening, StringComparison.Ordinal) ? WordsOf(text) : text.TrimEnd('\0');
    }

    public static nint Write(nint to, int format, string text)
    {
        Stream* stream = (Stream*)to;
        byte[] data = EncodingOf(format).GetBytes((format & Rich) != 0 ? RichOf(text) : text);
        int at = 0;
        while (at < data.Length)
        {
            int took = 0;
            fixed (byte* from = &data[at])
            {
                stream->Failure = stream->Call(stream->Cookie, from, Math.Min(Piece, data.Length - at), &took);
            }
            if (stream->Failure != 0 || took <= 0)
            {
                break;
            }
            at += took;
        }
        return at;
    }

    private static Encoding EncodingOf(int format) => (format & Unicode) != 0 ? Encoding.Unicode : Encoding.Latin1;

    private static string RichOf(string text)
    {
        StringBuilder rich = new(Opening + "1\\ansi\\deff0{\\fonttbl{\\f0 Segoe UI;}}\r\n\\pard\\fs18 ");
        foreach (char c in text)
        {
            _ = c switch
            {
                '\\' or '{' or '}' => rich.Append('\\').Append(c), '\n' => rich.Append("\\par\r\n"), > '\x7F' => rich.Append("\\u").Append((short)c).Append('?'), _ => rich.Append(c),
            };
        }
        return rich.Append('}').ToString();
    }

    /// <summary>The words of a rich text: its groups of fonts, colors and the like passed over, its marks with them.</summary>
    public static string WordsOf(string rich)
    {
        const int Hexadecimal = 16;
        StringBuilder text = new();
        Stack<bool> groups = new([false]);
        int passing = 0;
        for (int i = 0; i < rich.Length; i++)
        {
            char c = rich[i];
            switch (c)
            {
                case '{':
                    groups.Push(groups.Peek() || IsPassedOver(rich.AsSpan(i + 1)));
                    break;
                case '}' when groups.Count > 1:
                    groups.Pop();
                    break;
                case '\\' when i + 1 < rich.Length && !char.IsAsciiLetter(rich[i + 1]):
                    i++;
                    if (rich[i] == '\'' && i + 2 < rich.Length)
                    {
                        Add((char)Convert.ToInt32(rich.Substring(i + 1, 2), Hexadecimal));
                        i += 2;
                    }
                    else if (rich[i] != '*')
                    {
                        Add(rich[i] == '~' ? ' ' : rich[i]);
                    }
                    break;
                case '\\':
                    int from = i + 1;
                    for (i = from; i < rich.Length && char.IsAsciiLetter(rich[i]); i++)
                    {
                    }
                    string mark = rich[from..i];
                    int number = i;
                    for (; i < rich.Length && (char.IsAsciiDigit(rich[i]) || (rich[i] == '-' && i == number)); i++)
                    {
                    }
                    if (mark is "par" or "line")
                    {
                        Add('\n');
                    }
                    else if (mark == "tab")
                    {
                        Add('\t');
                    }
                    else if (mark == "u" && int.TryParse(rich.AsSpan(number, i - number), System.Globalization.CultureInfo.InvariantCulture, out int character))
                    {
                        Add((char)(ushort)character);
                        passing = 1;
                    }
                    // A space after a mark ends it, and is not the text's.
                    i -= i < rich.Length && rich[i] == ' ' ? 0 : 1;
                    break;
                case '\r' or '\n' or '\0':
                    break;
                default:
                    Add(c);
                    break;
            }
        }
        return text.ToString().TrimEnd('\n');

        void Add(char c)
        {
            // What stands in for a character a reader of no Unicode cannot show comes after it.
            if (passing > 0)
            {
                passing--;
            }
            else if (!groups.Peek())
            {
                text.Append(c);
            }
        }
    }

    /// <summary>Whether a group is none of the text: a table's, a picture's, or one marked to be passed over.</summary>
    private static bool IsPassedOver(ReadOnlySpan<char> group)
    {
        foreach (string mark in new[] { "\\*", "\\fonttbl", "\\colortbl", "\\stylesheet", "\\info", "\\pict", "\\header", "\\footer" })
        {
            if (group.StartsWith(mark, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}
