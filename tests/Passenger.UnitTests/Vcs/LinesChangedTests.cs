using System.Text;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>The lines a change adds and removes, counted without a diff made, are those of the diff that shows it; and the
/// texts they are counted from come out of git's answer whole, one at a time.</summary>
public sealed class LinesChangedTests
{
    [Fact]
    public void Two_texts_differ_by_the_lines_their_diffs_changes_hold_over_random_edits_line_breaks_and_ends()
    {
        Random random = new(3728);
        string[] words = ["a", "b", "c", "", "d e"];
        for (int round = 0; round < 400; round++)
        {
            string before = Text();
            string after = random.Next(6) == 0 ? string.Empty : Text();
            FileDiff diff = FileDiff.Compare(before, TextSnapshot.From(after));
            LinesChanged counted = LinesChanged.Between(before, after);
            Assert.True(counted == LinesChanged.Of(diff.Hunks),
                $"Round {round}: {counted} counted, where the diff shows {LinesChanged.Of(diff.Hunks)}, from {before.ReplaceLineEndings("|")} to {after.ReplaceLineEndings("|")}");
            Assert.True(LineDiff.Count(before) == LineDiff.Lines(before).Length, $"{LineDiff.Count(before)} lines counted of the {LineDiff.Lines(before).Length} in {before.ReplaceLineEndings("|")}");
        }

        string Text()
        {
            StringBuilder text = new();
            for (int line = random.Next(12); line > 0; line--)
            {
                text.Append(words[random.Next(words.Length)]).Append(line == 1 && random.Next(3) == 0 ? string.Empty : random.Next(4) == 0 ? "\r\n" : "\n");
            }
            return text.ToString();
        }
    }

    [Fact]
    public async Task Each_text_of_gits_answer_comes_in_turn_and_none_of_one_that_is_binary_missing_or_too_long()
    {
        byte[] output = [.. Answer("aaaa", "one\n"), .. Answer("bbbb", "x\0y"), .. "cccc missing\n"u8, .. Answer("dddd", new string('l', 40)), .. Answer("eeee", ""), .. Answer("ffff", "last")];
        for (int piece = 1; piece < 20; piece += 6)
        {
            List<string?> read = [];
            await BlobProbe.EachTextAsync(new ChunkedStream(output, piece), 6, longest: 30, (at, bytes) =>
            {
                Assert.Equal(read.Count, at);
                read.Add(bytes is null ? null : Encoding.UTF8.GetString(bytes));
            });
            Assert.Equal(["one\n", null, null, null, "", "last"], read);
        }

        static byte[] Answer(string blob, string text) => Encoding.UTF8.GetBytes($"{blob} blob {Encoding.UTF8.GetByteCount(text)}\n{text}\n");
    }
}
