using System.Text;
using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>A file's bytes read by the byte-order mark they start with, and the bytes a save writes of what was read; a
/// file on disk read into one array of its length, whole or on after its first bytes, and its bytes decoded into one
/// string of their length.</summary>
public sealed class FileTextTests
{
    private const string Code = "class Café\r\n{\r\n    // 🚀 ü\r\n}\r\n";

    [Fact]
    public void A_files_bytes_are_read_by_their_mark_and_a_save_writes_them_as_they_were_read() => Cases.All(
        ("A UTF 32 file with its mark reads as its text and saves back byte for byte", A_UTF_32_file_with_its_mark_reads_as_its_text_and_saves_back_byte_for_byte),
        ("A UTF 16 file with its mark still reads as UTF 16", A_UTF_16_file_with_its_mark_still_reads_as_UTF_16),
        ("A file is read into one array of its length", A_file_is_read_into_one_array_of_its_length),
        ("A file read on after its probe is read into one array of its length", A_file_read_on_after_its_probe_is_read_into_one_array_of_its_length),
        ("A file's bytes decode as a reader looking for their mark reads them, into one string of their length", A_files_bytes_decode_as_a_reader_looking_for_their_mark_reads_them_into_one_string_of_their_length),
        ("A file in a double byte system code page reads in it and saves back byte for byte", A_file_in_a_double_byte_system_code_page_reads_in_it_and_saves_back_byte_for_byte));

    private void A_UTF_32_file_with_its_mark_reads_as_its_text_and_saves_back_byte_for_byte() => Cases.Each<bool>(
    [
        false,
        true,
    ], bigEndian =>
    {
        byte[] bytes = [.. new UTF32Encoding(bigEndian, byteOrderMark: true).GetPreamble(), .. new UTF32Encoding(bigEndian, byteOrderMark: false).GetBytes(Code)];

        FileText? read = FileText.FromBytes(bytes);

        Assert.True(read is not null, "A UTF-32 file was taken for binary, shown as bytes and never editable");
        Assert.True(read.Text == Code, $"A UTF-32 file read as {read.EncodingName} showed '{read.Text}', its characters wrong");
        Assert.Equal(bigEndian ? "UTF-32 BE" : "UTF-32 LE", read.EncodingName);
        Assert.True(FileText.Encoded(read.Text, read.Encoding, read.HasBom, read.CrBreaks).AsSpan().SequenceEqual(bytes), $"Saving a UTF-32 file read as {read.EncodingName} wrote other bytes, corrupting it");
    });

    private void A_UTF_16_file_with_its_mark_still_reads_as_UTF_16()
    {
        byte[] bytes = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Code)];

        FileText? read = FileText.FromBytes(bytes);

        Assert.True(read is not null, "A UTF-16 LE file was taken for binary");
        Assert.True(read.Text == Code, $"A UTF-16 LE file read as {read.EncodingName} showed '{read.Text}', not its text");
        Assert.Equal("UTF-16 LE", read.EncodingName);
        Assert.True(FileText.Encoded(read.Text, read.Encoding, read.HasBom, read.CrBreaks).AsSpan().SequenceEqual(bytes), "Saving a UTF-16 LE file wrote other bytes");
    }

    /// <summary>A large file and an empty one, read as an open file is: each into one array of its length, so a file opened,
    /// changed on disk or saved costs its bytes once rather than the copies a growing buffer makes.</summary>
    private void A_file_is_read_into_one_array_of_its_length()
    {
        string folder = Directory.CreateTempSubdirectory("passenger-unit-").FullName;
        try
        {
            byte[] large = [.. Enumerable.Range(0, 2_000_000).Select(i => (byte)(i % 64 == 63 ? '\n' : 'a' + i % 26))];
            string path = Path.Join(folder, "Large.cs");
            string empty = Path.Join(folder, "Empty.cs");
            File.WriteAllBytes(path, large);
            File.WriteAllBytes(empty, []);
            Assert.Empty(FileText.Read(empty));
            FileText.Read(path);

            long before = GC.GetAllocatedBytesForCurrentThread();
            byte[] read = FileText.Read(path);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.True(read.AsSpan().SequenceEqual(large), "A file read back other than it was written");
            Assert.True(allocated <= large.Length + 4 * 1024,
                $"Reading a {large.Length:N0}-byte file allocated {allocated:N0} bytes, so every file opened or changed on disk costs its size again and again");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The rest of a file after its first bytes were probed, as Local History reads what it keeps: in one array of
    /// the file's length, the probed bytes first; and from a stream of no length, as it comes.</summary>
    private void A_file_read_on_after_its_probe_is_read_into_one_array_of_its_length()
    {
        byte[] file = [.. Enumerable.Range(0, 300_000).Select(i => (byte)('a' + i % 26))];
        using MemoryStream warm = new(file);
        warm.ReadAtLeast(new byte[FileText.BinaryProbe], FileText.BinaryProbe);
        FileText.ReadRest(warm, file.AsSpan(0, FileText.BinaryProbe));

        using MemoryStream stream = new(file);
        byte[] probe = new byte[FileText.BinaryProbe];
        stream.ReadAtLeast(probe, probe.Length);
        long before = GC.GetAllocatedBytesForCurrentThread();
        byte[] read = FileText.ReadRest(stream, probe);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(read.AsSpan().SequenceEqual(file), "A file read on after its probe came back other than it is");
        Assert.True(allocated <= file.Length + 1024,
            $"Reading a {file.Length:N0}-byte file on after its probe allocated {allocated:N0} bytes, so each file Local History keeps costs its size again and again");
        Assert.Equal(file, FileText.ReadRest(new Unsized(file.AsSpan(4).ToArray()), file.AsSpan(0, 4)));
    }

    /// <summary>A file's bytes as text, as test discovery reads each file it parses: what a reader that looks for a BOM reads
    /// of each mark, none and bytes that are no UTF-8, and of 2 MB the string alone, where reading it to its end grew a
    /// buffer of its length on the way.</summary>
    private void A_files_bytes_decode_as_a_reader_looking_for_their_mark_reads_them_into_one_string_of_their_length()
    {
        byte[][] files =
        [
            Encoding.UTF8.GetBytes(Code),
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Code)],
            [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Code)],
            [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(Code)],
            [.. new UTF32Encoding(bigEndian: false, byteOrderMark: true).GetPreamble(), .. new UTF32Encoding(bigEndian: false, byteOrderMark: false).GetBytes(Code)],
            [.. Encoding.UTF8.GetBytes("class A"), 0xC3, 0x28, 0xFF, .. Encoding.UTF8.GetBytes(" { }\n")],
            [],
        ];
        foreach (byte[] file in files)
        {
            using StreamReader reader = new(new MemoryStream(file), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string read = reader.ReadToEnd();
            Assert.True(FileText.Decoded(file) == read, $"Bytes beginning {Convert.ToHexString(file.AsSpan(0, Math.Min(4, file.Length)))} decoded as '{FileText.Decoded(file)}', where a reader reads '{read}'");
        }

        byte[] large = [.. Enumerable.Range(0, 2_000_000).Select(i => (byte)(i % 64 == 63 ? '\n' : 'a' + i % 26))];
        FileText.Decoded(large);
        long before = GC.GetAllocatedBytesForCurrentThread();
        string text = FileText.Decoded(large);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(large.Length, text.Length);
        Assert.True(allocated <= 2L * large.Length + 1024,
            $"Decoding a {large.Length:N0}-byte file allocated {allocated:N0} bytes beside its string's {2L * large.Length:N0}, so every file test discovery reads costs its size again");
    }

    /// <summary>A file with no BOM on a Windows whose ANSI code page takes two bytes a character, as the compiler reads it
    /// there: in that code page, named as the status bar names it, and saved back byte for byte; the same text in UTF-8
    /// still read as UTF-8; and bytes the code page has no character for read as Latin-1, every byte kept. A system whose
    /// code page is UTF-8 reads what is not UTF-8 in windows-1252.</summary>
    private void A_file_in_a_double_byte_system_code_page_reads_in_it_and_saves_back_byte_for_byte()
    {
        Cases.Each<(int CodePage, string Name, string Text)>(
        [
            (936, "GBK", "// 中文测试\r\nclass 中文 { }\r\n"),
            (950, "Big5", "// 中文測試\r\nclass 中文 { }\r\n"),
            (932, "Shift_JIS", "// 日本語のテスト\r\nclass 中文 { }\r\n"),
            (949, "windows-949", "// 한국어 시험\r\nclass 中文 { }\r\n"),
        ], row =>
        {
            Encoding codePage = CodePagesEncodingProvider.Instance.GetEncoding(row.CodePage)!;
            FileEncoding system = FileEncoding.EightBitOf(codePage);
            byte[] bytes = codePage.GetBytes(row.Text);

            FileText? read = FileText.FromBytes(bytes, null, null, system);

            Assert.True(read is not null, $"A {row.Name} file on a {row.Name} Windows was taken for binary");
            Assert.True(read.Text == row.Text, $"A {row.Name} file on a {row.Name} Windows read as {read.EncodingName} showed '{read.Text}', not its text as the compiler reads it");
            Assert.Equal(row.Name, read.EncodingName);
            Assert.True(FileText.Encoded(read.Text, read.Encoding, read.HasBom, read.CrBreaks).AsSpan().SequenceEqual(bytes), $"Saving a {row.Name} file read as {read.EncodingName} wrote other bytes");
            FileText? utf8 = FileText.FromBytes(Encoding.UTF8.GetBytes(row.Text), null, null, system);
            Assert.True(utf8 is { EncodingName: "UTF-8" } && utf8.Text == row.Text, $"A UTF-8 file on a {row.Name} Windows did not read as UTF-8");
            // A lead byte with a line break for its second byte, a character in none of them.
            byte[] none = [.. "// "u8, 0x81, .. "\n"u8];
            FileText? latin = FileText.FromBytes(none, null, null, system);
            Assert.True(latin is { EncodingName: "ISO-8859-1" } && FileText.Encoded(latin.Text, latin.Encoding, latin.HasBom).AsSpan().SequenceEqual(none),
                $"Bytes {row.Name} has no character for did not read as Latin-1, which saves them back as they were");
        }, row => row.Name);
        Assert.Equal(FileEncoding.Windows1252, FileEncoding.EightBitOf(Encoding.UTF8));
    }

    /// <summary>A stream that says nothing of its length, as a pipe's does.</summary>
    private sealed class Unsized(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
