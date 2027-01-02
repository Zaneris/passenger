using System.Text;

namespace Passenger.Text;

/// <summary>A text file read on as it comes, as an import reads one too long to hold: in the encoding <see cref="FileText.Load"/> reads it in, found by
/// reading it through once. A byte that encoding has no character for stops it, its line named, where the editor shows a sign in its place.</summary>
public static class ReadThrough
{
    private const int Chunk = 1 << 16;

    /// <summary>The encoding a file is read in, each of its bytes read by it: its BOM's, <paramref name="chosen"/> (one the person chose for it) where that
    /// reads it, UTF-8, else the 8-bit one its .editorconfig names or the system's. Throws <see cref="UnreadBytesException"/> where none does, and
    /// <see cref="NotTextFileException"/> for a binary file.</summary>
    public static Encoding EncodingOf(string path, Encoding? chosen = null, CancellationToken cancel = default) =>
        EncodingOf(path, chosen, () => EditorConfig.For(path).Charset, FileEncoding.EightBit, cancel);

    /// <summary>The same on a system that reads bytes not UTF-8 in <paramref name="system"/>.</summary>
    internal static Encoding EncodingOf(string path, Encoding? chosen, Func<FileEncoding?> configured, FileEncoding system, CancellationToken cancel)
    {
        using Stream stream = FileText.OpenRead(path);
        byte[] first = new byte[FileText.BinaryProbe];
        ReadOnlySpan<byte> probe = first.AsSpan(0, stream.ReadAtLeast(first, first.Length, throwOnEndOfStream: false));
        if (FileText.Bom(probe) is { } bom)
        {
            return Strict(bom) is var marked && Unread(marked) is { } at ? throw new UnreadBytesException(path, at) : marked;
        }
        if (FileText.LooksBinary(probe))
        {
            throw new NotTextFileException(path);
        }
        if (chosen is not null and not UnicodeEncoding && Strict(chosen) is var asked && Unread(asked) is null)
        {
            return asked;
        }
        Encoding utf8 = Strict(new UTF8Encoding(false));
        if (Unread(utf8) is null)
        {
            return utf8;
        }
        Encoding eightBit = Strict(configured() is { IsUnicode: false } named ? named.Encoding : system.Encoding);
        return Unread(eightBit) is { } line ? throw new UnreadBytesException(path, line) : eightBit;

        long? Unread(Encoding encoding)
        {
            stream.Position = 0;
            return LineUnread(stream, encoding, cancel);
        }
    }

    /// <summary>The file's text from its start, its BOM left out, in the encoding <see cref="EncodingOf(string, Encoding?, CancellationToken)"/> gave.</summary>
    public static StreamReader Open(string path, Encoding encoding) => new(FileText.OpenRead(path), encoding, detectEncodingFromByteOrderMarks: false);

    /// <summary>The same as UTF-8's bytes, for a reader that takes those alone (JSON's).</summary>
    public static Stream OpenUtf8(string path, Encoding encoding) =>
        encoding.CodePage == Encoding.UTF8.CodePage ? FileText.OpenRead(path) : Encoding.CreateTranscodingStream(FileText.OpenRead(path), encoding, Encoding.UTF8);

    private static Encoding Strict(Encoding encoding)
    {
        Encoding strict = (Encoding)encoding.Clone();
        strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        return strict;
    }

    /// <summary>The line, counting from 1, of the first byte the encoding doesn't read; null where it reads them all.</summary>
    private static long? LineUnread(Stream stream, Encoding strict, CancellationToken cancel)
    {
        Decoder decoder = strict.GetDecoder();
        byte[] bytes = new byte[Chunk];
        char[] chars = new char[strict.GetMaxCharCount(Chunk)];
        long line = 1;
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            int read = stream.Read(bytes);
            try
            {
                line += chars.AsSpan(0, decoder.GetChars(bytes, 0, read, chars, 0, flush: read == 0)).Count('\n');
            }
            catch (DecoderFallbackException unread)
            {
                Encoding lenient = (Encoding)strict.Clone();
                lenient.DecoderFallback = DecoderFallback.ReplacementFallback;
                return line + lenient.GetString(bytes, 0, Math.Clamp(unread.Index, 0, read)).AsSpan().Count('\n');
            }
            if (read == 0)
            {
                return null;
            }
        }
    }
}

/// <summary>A file with a byte that no encoding it may be in reads, said with its line.</summary>
public sealed class UnreadBytesException(string path, long line) : IOException(TextWords.UnreadBytes(file: Path.GetFileName(path), line: Core.Numbers.Words(line)).English), Core.IWordedFailure
{
    public Core.Words Why { get; } = TextWords.UnreadBytes(file: Path.GetFileName(path), line: Core.Numbers.Words(line));
}
