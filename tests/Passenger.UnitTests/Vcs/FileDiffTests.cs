using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>A file's text compared with its last commit through the comparison before it, as each pause in typing
/// compares it, finds what a comparison of that text alone finds, at the cost of the lines the typing changed.</summary>
public sealed class FileDiffTests
{
    /// <summary>A character typed in a line of a file of 20,000, a line near it changed since the last commit too, compared
    /// through the comparison before it: a reference a line and the changed lines' own, never the text copied and split
    /// again (over 100 bytes a line), nor a search's room for both files' whole lengths (16 bytes a line more).</summary>
    [Fact]
    public void A_key_in_a_file_of_twenty_thousand_lines_is_compared_at_the_cost_of_a_reference_a_line()
    {
        const int Lines = 20_000;
        string head = string.Concat(Enumerable.Range(0, Lines).Select(i => $"    int value{i} = {i};\n"));
        TextSnapshot text = TextSnapshot.From(head);
        text = text.Replace(text.GetLineStart(9_010), 0, "x");
        FileDiff diff = FileDiff.Compare(head, text);
        long least = long.MaxValue;
        for (int key = 0; key < 3; key++)
        {
            text = text.Replace(text.GetLineStart(9_000), 0, "x");
            long before = GC.GetAllocatedBytesForCurrentThread();
            diff = diff.Compare(text);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal([new ChangeMark(9_000, 1, ChangeMarkKind.Modified), new ChangeMark(9_010, 1, ChangeMarkKind.Modified)], diff.Marks);
        TestContext.Current.TestOutputHelper?.WriteLine($"A key in a file of {Lines:N0} lines was compared in {least:N0} bytes");
        Assert.True(least < 12 * Lines,
            $"Comparing a file of {Lines:N0} lines with its last commit after a key allocated {least / 1024} KB, {least / Lines} bytes a line: each pause in typing copied the file, or made room to search all of it");
    }

    /// <summary>Seeded random edits (lines typed in, split, joined, added and taken at either end, CRLF breaks, a final
    /// break added and taken), each text compared through the one before it and alone: the same hunks and bars.</summary>
    [Fact]
    public void A_text_compared_through_the_comparison_before_it_finds_what_one_compared_alone_finds()
    {
        Random random = new(2807);
        string[] words = ["int", "value", " ", "=", ";", "\n", "\n", "\r\n", "{", "}", "// note", "\t"];
        string head = string.Concat(Enumerable.Range(0, 400).Select(i => $"line {i % 37}\n"));
        TextSnapshot text = TextSnapshot.From(head);
        FileDiff diff = FileDiff.Compare(head, text);
        for (int step = 0; step < 300; step++)
        {
            int at = random.Next(text.Length + 1);
            int kind = random.Next(10);
            text = kind switch
            {
                < 5 => text.Replace(at, 0, words[random.Next(words.Length)]),
                < 8 => text.Replace(at, Math.Min(random.Next(1, 12), text.Length - at), string.Empty),
                8 => text.Length > 0 && text[text.Length - 1] == '\n' ? text.Replace(text.Length - 1, 1, string.Empty) : text.Replace(text.Length, 0, "\n"),
                _ => text.Replace(0, 0, "added first\n"),
            };
            diff = diff.Compare(text);
            FileDiff alone = FileDiff.Compare(head, text);
            Assert.True(diff.Hunks.SequenceEqual(alone.Hunks) && diff.Marks.SequenceEqual(alone.Marks),
                $"After step {step} (seed 2807), the text compared through the comparison before it found [{string.Join(", ", diff.Hunks.Take(6))}], "
                + $"compared alone [{string.Join(", ", alone.Hunks.Take(6))}]: its change bars would stand on other lines than the file's changes");
        }
    }
}
