using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Unicode;

namespace Passenger.Core;

/// <summary>The encoding a child's output and errors are read in: UTF-8, which a .NET program writes on the console it
/// shares with Passenger (<see cref="SharedConsole"/>), and on Windows each line whose bytes are no UTF-8 read in the
/// system's ANSI code page, as a program that writes its own way writes there whatever its console's code page (Python,
/// Java, a C program's narrow text, a .NET program that set its console's code page itself). A line ends at a line feed, a
/// carriage return or a NUL, which no character of a code page holds; what a line showed as UTF-8 before a byte of it read
/// otherwise stays as shown, the rest of the line read in the code page. A program a person types into has one of its own
/// (<see cref="ForTyping()"/>), which writes what is typed as the program last wrote beyond ASCII.</summary>
public sealed class ChildEncoding : Encoding
{
    private static readonly UTF8Encoding Utf8Text = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The longest start of a UTF-8 character a read may end in, held for the next.</summary>
    private const int MostHeld = 3;

    private readonly Encoding codePage;

    /// <summary>The bytes that begin a character of two in <see cref="codePage"/>; none in a code page of one byte each.</summary>
    private readonly bool[] leads = new bool[256];

    private readonly bool hasLeads;

    /// <summary>Whether what is typed follows the program's output (<see cref="ForTyping()"/>), else always UTF-8.</summary>
    private readonly bool follows;

    /// <summary>Whether the program's last output beyond ASCII came in the code page, as typed text then goes.</summary>
    private volatile bool lastInCodePage;

    internal ChildEncoding(Encoding codePage, bool follows = false)
    {
        this.codePage = codePage;
        this.follows = follows;
        Span<byte> pair = stackalloc byte[2];
        for (int first = 0x80; first <= 0xFF; first++)
        {
            pair[0] = (byte)first;
            // Read with a byte after it that ends a character of two in every such code page, a lead makes one character.
            pair[1] = 0xA1;
            bool lead = codePage.GetCharCount(pair) == 1;
            pair[1] = (byte)'A';
            leads[first] = lead || codePage.GetCharCount(pair) == 1;
            hasLeads |= leads[first];
        }
    }

    /// <summary>This system's: on Windows, unless its ANSI code page is UTF-8 itself, UTF-8 with that code page for a line
    /// that is none; elsewhere UTF-8 alone, as programs write there.</summary>
    public static Encoding OfSystem { get; } = Made();

    private static Encoding Made()
    {
        if (!OperatingSystem.IsWindows())
        {
            return Utf8Text;
        }
        // Code page 0 is the system's ANSI code page, which the code pages' provider knows on Windows alone.
        Encoding? ansi = CodePagesEncodingProvider.Instance.GetEncoding(0);
        return ansi is null || ansi.CodePage == Utf8Text.CodePage ? Utf8Text : new ChildEncoding(ansi);
    }

    /// <summary>An encoding of its own for a program a person types into, its output and errors read as
    /// <see cref="OfSystem"/> reads them: what is typed goes in the encoding the program's last output beyond ASCII came
    /// in, UTF-8 until it wrote any, as a program reads its input as it writes (a .NET program in its console's UTF-8, a
    /// C program's narrow reads in the code page). UTF-8 alone where <see cref="OfSystem"/> is.</summary>
    public static Encoding ForTyping() => OfSystem is ChildEncoding reading ? new ChildEncoding(reading.codePage, follows: true) : Utf8Text;

    /// <summary>Gives a start whose input a person types one encoding <see cref="ForTyping()"/> for its input, output and errors.</summary>
    public static void ForTyping(ProcessStartInfo start)
    {
        Encoding typed = ForTyping();
        start.StandardInputEncoding = typed;
        start.StandardOutputEncoding = typed;
        start.StandardErrorEncoding = typed;
    }

    /// <summary>What typed text is written in now.</summary>
    private Encoding Writing => lastInCodePage ? codePage : Utf8Text;

    public override int GetByteCount(char[] chars, int index, int count) => Writing.GetByteCount(chars, index, count);

    public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex) => Writing.GetBytes(chars, charIndex, charCount, bytes, byteIndex);

    /// <summary>The bytes of a text in one encoding, though the program's output may change it between counting and writing.</summary>
    public override byte[] GetBytes(string s) => Writing.GetBytes(s);

    public override byte[] GetBytes(char[] chars, int index, int count) => Writing.GetBytes(chars, index, count);

    public override int GetMaxByteCount(int charCount) => Math.Max(Utf8Text.GetMaxByteCount(charCount), codePage.GetMaxByteCount(charCount));

    public override Encoder GetEncoder() => follows ? new TypedEncoder(this) : Utf8Text.GetEncoder();

    /// <summary>A byte reads as at most one character, but four of UTF-8 as two, a read's held bytes before them.</summary>
    public override int GetMaxCharCount(int byteCount) => Math.Max(byteCount + MostHeld, codePage.GetMaxCharCount(byteCount + MostHeld));

    public override int GetCharCount(byte[] bytes, int index, int count) => GetCharCount(bytes.AsSpan(index, count));

    public override int GetCharCount(ReadOnlySpan<byte> bytes)
    {
        Line line = default;
        return Count(ref line, bytes, flush: true);
    }

    public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) =>
        GetChars(bytes.AsSpan(byteIndex, byteCount), chars.AsSpan(charIndex));

    public override int GetChars(ReadOnlySpan<byte> bytes, Span<char> chars)
    {
        Line line = default;
        return Read(ref line, bytes, chars, flush: true);
    }

    public override Decoder GetDecoder() => new LineDecoder(this);

    /// <summary>What <see cref="Read"/> would make of the bytes, the line as it was left unchanged.</summary>
    private int Count(ref Line line, ReadOnlySpan<byte> bytes, bool flush)
    {
        Line copy = line;
        char[] room = ArrayPool<char>.Shared.Rent(GetMaxCharCount(bytes.Length));
        try
        {
            return Read(ref copy, bytes, room, flush);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(room);
        }
    }

    /// <summary>The bytes as characters, a line at a time, the line read so far going on from where the last read left it;
    /// <paramref name="flush"/> at the text's end, which reads a character cut short in the code page.</summary>
    private int Read(ref Line line, ReadOnlySpan<byte> bytes, Span<char> chars, bool flush)
    {
        int written = 0;
        while (!bytes.IsEmpty)
        {
            int end = bytes.IndexOfAny((byte)'\n', (byte)'\r', (byte)0);
            ReadOnlySpan<byte> part = end < 0 ? bytes : bytes[..(end + 1)];
            written += ReadPart(ref line, part, chars[written..], ends: end >= 0);
            bytes = bytes[part.Length..];
        }
        if (flush)
        {
            written += codePage.GetChars(line.Bytes[..line.Count], chars[written..]);
            line = default;
        }
        return written;
    }

    /// <summary>A line's part, its end the last byte where <paramref name="ends"/>, after the bytes the last read held.</summary>
    private int ReadPart(ref Line line, ReadOnlySpan<byte> part, Span<char> chars, bool ends)
    {
        byte[]? joined = null;
        if (line.Count > 0)
        {
            joined = ArrayPool<byte>.Shared.Rent(line.Count + part.Length);
            line.Bytes[..line.Count].CopyTo(joined);
            part.CopyTo(joined.AsSpan(line.Count));
            part = joined.AsSpan(0, line.Count + part.Length);
            line.Count = 0;
        }
        try
        {
            int written = line.InCodePage ? InCodePage(ref line, part, chars, ends) : InUtf8(ref line, part, chars, ends);
            if (ends)
            {
                line = default;
            }
            return written;
        }
        finally
        {
            if (joined is not null)
            {
                ArrayPool<byte>.Shared.Return(joined);
            }
        }
    }

    private int InUtf8(ref Line line, ReadOnlySpan<byte> part, Span<char> chars, bool ends)
    {
        int whole = WholeUtf8(part, ends);
        if (whole < 0)
        {
            line.InCodePage = true;
            return InCodePage(ref line, part, chars, ends);
        }
        Hold(ref line, part[whole..]);
        Heard(part[..whole], inCodePage: false);
        return Utf8Text.GetChars(part[..whole], chars);
    }

    private int InCodePage(ref Line line, ReadOnlySpan<byte> part, Span<char> chars, bool ends)
    {
        ReadOnlySpan<byte> body = ends ? part[..^1] : part;
        Heard(body, inCodePage: true);
        int whole = WholeInCodePage(body);
        int written = codePage.GetChars(body[..whole], chars);
        if (!ends)
        {
            Hold(ref line, body[whole..]);
            return written;
        }
        // A lead with no byte after it before the line's end reads alone, never taking the end for its second byte.
        written += codePage.GetChars(body[whole..], chars[written..]);
        chars[written] = (char)part[^1];
        return written + 1;
    }

    /// <summary>How much of the part is whole UTF-8 characters, the rest the start of one a later read ends, unless the
    /// line ends; -1 where it is no UTF-8.</summary>
    private static int WholeUtf8(ReadOnlySpan<byte> part, bool ends)
    {
        if (Utf8.IsValid(part))
        {
            return part.Length;
        }
        if (ends)
        {
            return -1;
        }
        int start = part.Length - 1;
        while (start > 0 && start > part.Length - 1 - MostHeld && (part[start] & 0xC0) == 0x80)
        {
            start--;
        }
        Span<char> room = stackalloc char[2];
        return Utf8.IsValid(part[..start])
            && Utf8.ToUtf16(part[start..], room, out _, out _, replaceInvalidSequences: false, isFinalBlock: false) == OperationStatus.NeedMoreData
            ? start : -1;
    }

    /// <summary>How much of a line's bytes is whole characters of the code page, a lead at its end waiting for its second.</summary>
    private int WholeInCodePage(ReadOnlySpan<byte> body)
    {
        if (!hasLeads)
        {
            return body.Length;
        }
        int at = 0;
        while (at < body.Length)
        {
            if (!leads[body[at]])
            {
                at++;
            }
            else if (at + 1 < body.Length)
            {
                at += 2;
            }
            else
            {
                return at;
            }
        }
        return body.Length;
    }

    /// <summary>Notes the encoding output beyond ASCII came in, where typed text follows it.</summary>
    private void Heard(ReadOnlySpan<byte> read, bool inCodePage)
    {
        if (follows && read.IndexOfAnyExceptInRange((byte)0, (byte)0x7F) >= 0)
        {
            lastInCodePage = inCodePage;
        }
    }

    private static void Hold(ref Line line, ReadOnlySpan<byte> rest)
    {
        rest.CopyTo(line.Bytes);
        line.Count = rest.Length;
    }

    /// <summary>The line read so far: the bytes of a character a read ended within, and whether it reads in the code page.</summary>
    private struct Line
    {
        public HeldBytes Bytes;
        public int Count;
        public bool InCodePage;
    }

    [InlineArray(MostHeld)]
    private struct HeldBytes
    {
        private byte first;
    }

    /// <summary>A child's stream read as it comes, each read going on with the line the last left.</summary>
    private sealed class LineDecoder(ChildEncoding encoding) : Decoder
    {
        private Line line;

        public override int GetCharCount(byte[] bytes, int index, int count) => GetCharCount(bytes, index, count, flush: false);

        public override int GetCharCount(byte[] bytes, int index, int count, bool flush) => GetCharCount(bytes.AsSpan(index, count), flush);

        public override int GetCharCount(ReadOnlySpan<byte> bytes, bool flush) => encoding.Count(ref line, bytes, flush);

        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) =>
            GetChars(bytes, byteIndex, byteCount, chars, charIndex, flush: false);

        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex, bool flush) =>
            GetChars(bytes.AsSpan(byteIndex, byteCount), chars.AsSpan(charIndex), flush);

        public override int GetChars(ReadOnlySpan<byte> bytes, Span<char> chars, bool flush) => encoding.Read(ref line, bytes, chars, flush);

        public override void Reset() => line = default;
    }

    /// <summary>What is typed into the program, each write in the encoding its output last came in.</summary>
    private sealed class TypedEncoder(ChildEncoding encoding) : Encoder
    {
        private readonly Encoder utf8 = Utf8Text.GetEncoder();
        private readonly Encoder inCodePage = encoding.codePage.GetEncoder();

        private Encoder Now => encoding.lastInCodePage ? inCodePage : utf8;

        public override int GetByteCount(char[] chars, int index, int count, bool flush) => Now.GetByteCount(chars, index, count, flush);

        public override int GetByteCount(ReadOnlySpan<char> chars, bool flush) => Now.GetByteCount(chars, flush);

        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex, bool flush) =>
            Now.GetBytes(chars, charIndex, charCount, bytes, byteIndex, flush);

        public override int GetBytes(ReadOnlySpan<char> chars, Span<byte> bytes, bool flush) => Now.GetBytes(chars, bytes, flush);

        public override void Reset()
        {
            utf8.Reset();
            inCodePage.Reset();
        }
    }
}
