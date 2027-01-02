using System.Text;
using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>A file read on as it comes is read as the editor reads it whole, and a byte nothing reads stops it with its line.</summary>
public sealed class ReadThroughTests
{
    [Fact]
    public void A_long_file_is_read_in_the_encoding_the_editor_reads_it_in_or_stopped_at_the_line_it_cant() => Cases.Each(new (string Holds, Encoding? System, byte[] Bytes, string? Text, long Line)[]
    {
        ("UTF-8", null, Encoding.UTF8.GetBytes("a\nMüller\n"), "a\nMüller\n", 0),
        ("UTF-8 past its first chunks", null, Encoding.UTF8.GetBytes(Long + "Zoë\n"), Long + "Zoë\n", 0),
        ("UTF-8 with its mark", null, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("Zoë")], "Zoë", 0),
        ("UTF-16", null, [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("Zoë\n")], "Zoë\n", 0),
        ("Windows' ANSI code page, its first letter past ASCII late", null, [.. Encoding.ASCII.GetBytes(Long), .. "Zo"u8, 0xEB, (byte)'\n'], Long + "Zoë\n", 0),
        ("Japanese Windows' code page", CodePagesEncodingProvider.Instance.GetEncoding(932), CodePagesEncodingProvider.Instance.GetEncoding(932)!.GetBytes("日本\n"), "日本\n", 0),
        ("a mark and a byte that is no UTF-8", null, [0xEF, 0xBB, 0xBF, .. "a\nb\nc"u8, 0xFF, .. "\nd\n"u8], null, 3),
        ("a byte of neither UTF-8 nor the system's", CodePagesEncodingProvider.Instance.GetEncoding(932), [.. "a\n"u8, 0x81, .. "\nb\n"u8], null, 2),
        ("the same past the first chunks", CodePagesEncodingProvider.Instance.GetEncoding(932), [.. Encoding.ASCII.GetBytes(Long), 0x81, .. "\nb\n"u8], null, 20001),
    }, row =>
    {
        string folder = Directory.CreateTempSubdirectory("passenger-read-through").FullName;
        try
        {
            string path = Path.Combine(folder, "rows.csv");
            File.WriteAllBytes(path, row.Bytes);
            Encoding Found() => ReadThrough.EncodingOf(path, null, () => null, FileEncoding.EightBitOf(row.System), TestContext.Current.CancellationToken);
            if (row.Text is null)
            {
                Assert.Equal(TextWords.UnreadBytes(file: "rows.csv", line: Passenger.Core.Numbers.Words(row.Line)), Assert.Throws<UnreadBytesException>(Found).Why);
                return;
            }
            using (StreamReader reader = ReadThrough.Open(path, Found()))
            {
                Assert.Equal(row.Text, reader.ReadToEnd());
            }
            using StreamReader utf8 = new(ReadThrough.OpenUtf8(path, Found()), Encoding.UTF8);
            Assert.Equal(row.Text, utf8.ReadToEnd());
            Assert.Equal(FileText.FromBytes(row.Bytes, null, null, FileEncoding.EightBitOf(row.System))!.Text, row.Text);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }, row => row.Holds);

    /// <summary>More than one chunk of it, 20,000 lines.</summary>
    private static readonly string Long = string.Concat(Enumerable.Repeat("plain,row\n", 20000));
}
