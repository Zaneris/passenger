using System.Text;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A child's output read on Windows (ChildEncoding): each line as UTF-8 where it is, else in the system's code
/// page, as a program that writes its own way writes it there, whatever pieces its pipe cuts it into; and what is typed
/// into a program written as it last wrote.</summary>
public class ChildEncodingTests
{
    private static readonly Encoding Gbk = CodePagesEncodingProvider.Instance.GetEncoding(936)!;
    private static readonly Encoding Western = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private static readonly (string What, Encoding CodePage, byte[] Bytes, string Read)[] Texts =
    [
        ("UTF-8 lines of one to four bytes a character", Gbk, Encoding.UTF8.GetBytes("café 漢字 \U0001F600\r\nnext\n"), "café 漢字 \U0001F600\r\nnext\n"),
        ("a line of GBK among English words", Gbk, Gbk.GetBytes("Build 中文 done 你好\r\n"), "Build 中文 done 你好\r\n"),
        ("a line of UTF-8 and one of GBK in turn, each ended its own way", Gbk,
            [.. Encoding.UTF8.GetBytes("漢字 one\n"), .. Gbk.GetBytes("中文 two\r"), .. Encoding.UTF8.GetBytes("三 three\0"), .. Gbk.GetBytes("四 four")],
            "漢字 one\n中文 two\r三 three\0四 four"),
        ("a prompt in GBK with no line end", Gbk, Gbk.GetBytes("请输入名字: "), "请输入名字: "),
        ("a GBK lead with no second byte before its line ends", Gbk, [.. Gbk.GetBytes("中"), 0xD6, (byte)'\n', .. Gbk.GetBytes("文")],
            $"中{Gbk.GetString([0xD6])}\n文"),
        ("a line of Western Windows' code page", Western, Western.GetBytes("naïve café € 1\n"), "naïve café € 1\n"),
        ("UTF-8 cut short as the text ends, read in the code page", Gbk, [.. "ok "u8, 0xE6, 0xBC], $"ok {Gbk.GetString([0xE6, 0xBC])}"),
    ];

    [Fact]
    public void A_childs_lines_read_as_utf8_where_they_are_and_in_the_code_page_where_not_however_its_reads_are_cut() => Cases.All(
        ("Every line reads as written wherever its bytes are cut into two reads and a byte at a time", Every_line_reads_as_written_wherever_its_bytes_are_cut_into_two_reads_and_a_byte_at_a_time),
        ("A line read whole in the code page goes by the whole line though its first character would be UTF-8", A_line_read_whole_in_the_code_page_goes_by_the_whole_line_though_its_first_character_would_be_utf8),
        ("A decoders count is what it reads and leaves the line it was reading as it was", A_decoders_count_is_what_it_reads_and_leaves_the_line_it_was_reading_as_it_was),
        ("What is typed goes in the encoding the programs last output beyond ASCII came in and UTF-8 before any", What_is_typed_goes_in_the_encoding_the_programs_last_output_beyond_ASCII_came_in_and_UTF8_before_any));

    private static void Every_line_reads_as_written_wherever_its_bytes_are_cut_into_two_reads_and_a_byte_at_a_time() => Cases.Each(Texts, row =>
    {
        (string what, Encoding codePage, byte[] bytes, string expected) = row;
        ChildEncoding encoding = new(codePage);
        Assert.True(encoding.GetString(bytes) == expected, $"{what} read whole as [{encoding.GetString(bytes)}], not [{expected}]");
        for (int cut = 1; cut < bytes.Length; cut++)
        {
            int at = cut;
            string read = Read(encoding, bytes, reads => reads == 0 ? at : bytes.Length);
            Assert.True(read == expected, $"{what} cut after {cut} bytes read as [{read}], not [{expected}]");
        }
        Assert.Equal(expected, Read(encoding, bytes, _ => 1));
    }, row => row.What);

    /// <summary>A GBK character whose two bytes are UTF-8 too (胃, θ in UTF-8) first on a line the rest of which is not.</summary>
    private static void A_line_read_whole_in_the_code_page_goes_by_the_whole_line_though_its_first_character_would_be_utf8()
    {
        ChildEncoding encoding = new(Gbk);
        byte[] bytes = Gbk.GetBytes("胃中文\n");
        Assert.True(Read(encoding, bytes, _ => bytes.Length) == "胃中文\n", $"A GBK line beginning with a character UTF-8 also reads read as [{Read(encoding, bytes, _ => bytes.Length)}]");
    }

    private static void A_decoders_count_is_what_it_reads_and_leaves_the_line_it_was_reading_as_it_was()
    {
        Decoder decoder = new ChildEncoding(Gbk).GetDecoder();
        byte[] first = [.. Gbk.GetBytes("中文"), 0xD6];
        byte[] second = [0xD0, .. "\n"u8];
        char[] chars = new char[16];
        Assert.Equal(decoder.GetCharCount(first, 0, first.Length, flush: false), decoder.GetChars(first, 0, first.Length, chars, 0, flush: false));
        int counted = decoder.GetCharCount(second, 0, second.Length, flush: false);
        Assert.Equal(counted, decoder.GetCharCount(second, 0, second.Length, flush: false));
        int read = decoder.GetChars(second, 0, second.Length, chars, 2, flush: false);
        Assert.True(counted == read && new string(chars, 0, 2 + read) == "中文中\n",
            $"A lead held between two reads was counted as {counted} characters and read as [{new string(chars, 0, 2 + read)}]");
    }

    /// <summary>A program typed into through a writer as a process's input is, its output and errors heard by decoders of
    /// the same encoding: a Chinese Windows' program that prompts in GBK reads GBK, one that writes UTF-8 reads UTF-8, a
    /// line of ASCII says nothing of which, and the encoding every other program's output is read in writes UTF-8 alone.</summary>
    private static void What_is_typed_goes_in_the_encoding_the_programs_last_output_beyond_ASCII_came_in_and_UTF8_before_any()
    {
        ChildEncoding encoding = new(Gbk, follows: true);
        using MemoryStream input = new();
        using StreamWriter writer = new(input, encoding) { AutoFlush = true };
        Decoder output = encoding.GetDecoder();
        Decoder errors = encoding.GetDecoder();
        void Wrote(Decoder stream, byte[] bytes) => stream.GetChars(bytes, 0, bytes.Length, new char[encoding.GetMaxCharCount(bytes.Length)], 0, flush: false);
        void TypedAs(Encoding expected, string after)
        {
            int at = (int)input.Length;
            writer.Write("中文 typed\n");
            byte[] typed = input.ToArray()[at..];
            Assert.True(typed.AsSpan().SequenceEqual(expected.GetBytes("中文 typed\n")) && encoding.GetBytes("中文").AsSpan().SequenceEqual(expected.GetBytes("中文")),
                $"中文 typed {after} was written as {Convert.ToHexString(typed)}, not in {expected.WebName}, so the program reads something else");
        }

        TypedAs(Encoding.UTF8, "before the program wrote anything");
        Wrote(output, "ready\n"u8.ToArray());
        TypedAs(Encoding.UTF8, "after a line of ASCII");
        Wrote(output, Gbk.GetBytes("请输入名字: "));
        TypedAs(Gbk, "after a prompt in GBK with no line end");
        Wrote(output, "\nok\n"u8.ToArray());
        TypedAs(Gbk, "after GBK, then a line of ASCII");
        Wrote(output, Encoding.UTF8.GetBytes("名字: "));
        TypedAs(Encoding.UTF8, "after a prompt in UTF-8");
        Wrote(errors, Gbk.GetBytes("错误\n"));
        TypedAs(Gbk, "after an error written in GBK");

        ChildEncoding reading = new(Gbk);
        Wrote(reading.GetDecoder(), Gbk.GetBytes("中文\n"));
        using MemoryStream protocol = new();
        using (StreamWriter written = new(protocol, reading))
        {
            written.Write("中文");
        }
        Assert.True(protocol.ToArray().AsSpan().SequenceEqual(Encoding.UTF8.GetBytes("中文")) && reading.GetBytes("中文").AsSpan().SequenceEqual(Encoding.UTF8.GetBytes("中文")),
            "The encoding every program's output is read in wrote text in GBK after reading GBK, so git and the protocols Passenger speaks would misread their input");
    }

    private static string Read(Encoding encoding, byte[] bytes, Func<int, int> next) =>
        new StreamReader(new ChunkedStream(bytes, next), encoding, detectEncodingFromByteOrderMarks: false).ReadToEnd();
}
