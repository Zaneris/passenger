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

    /// <summary>All a caller hands over, and whether it is rich text.</summary>
    public static (string Text, bool IsRich) Read(nint from, int format)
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
        byte[] given = all.ToArray();
        ReadOnlySpan<byte> mark = Encoding.UTF8.Preamble;
        string text = (format & (Rich | Unicode)) == 0 && given.AsSpan().StartsWith(mark) ? Encoding.UTF8.GetString(given.AsSpan(mark.Length)) : EncodingOf(format).GetString(given);
        return (text.TrimEnd('\0'), (format & Rich) != 0 && text.StartsWith(Opening, StringComparison.Ordinal));
    }

    public static nint Write(nint to, int format, string text)
    {
        Stream* stream = (Stream*)to;
        byte[] data = EncodingOf(format).GetBytes(text);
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

    /// <summary>Rich text is told a byte a character, which says itself what one beyond the first 128 is; plain text is in the system's set of letters.</summary>
    private static Encoding EncodingOf(int format) => (format & Unicode) != 0 ? Encoding.Unicode : (format & Rich) != 0 ? Encoding.Latin1 : LetterCalls.PageOf(LetterCalls.Western);
}
