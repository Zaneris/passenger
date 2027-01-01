using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>Text given with one kind of line break found in a text that has both (<see cref="LineEndings.Occurrences"/>), and what
/// replaces it there (<see cref="LineEndings.Through"/>): an agent's edit gives its lines joined by "\n" whatever ends the file's.</summary>
public sealed class MixedBreaksTests
{
    /// <summary>In random texts of few letters and both breaks, text is found as often as in the same text with "\n" alone, and each
    /// place holds it but for its breaks.</summary>
    [Fact]
    public void Text_is_found_as_often_whichever_breaks_end_its_lines()
    {
        Random random = new(4246);
        for (int round = 0; round < 3_000; round++)
        {
            string had = Made(random, 40, ["\n", "\r\n"]);
            string sought = Made(random, 6, ["\n"]) is { Length: > 0 } made ? made : "\n";
            TextSnapshot plain = TextSnapshot.From(had.Replace("\r\n", "\n", StringComparison.Ordinal));
            TextSnapshot text = TextSnapshot.From(had);
            List<TextRange> found = [.. LineEndings.Occurrences(text, sought)];
            Assert.True(found.Count == plain.Occurrences(sought).Count() && found.All(range => text.GetText(range).Replace("\r\n", "\n", StringComparison.Ordinal) == sought),
                $"\"{Shown(sought)}\" was found at [{string.Join(", ", found)}] in \"{Shown(had)}\", round {round}");
        }
    }

    [Theory]
    [InlineData("a\nb\r\nc", "a\nB\nc", "a\nB\r\nc")]
    [InlineData("a\r\nb\nc", "a\nc", "a\r\nc")]
    [InlineData("a\nb", "a\nx\nb", "a\nx|b")]
    [InlineData("a\nb\r\nc\nd", "new\nb\nc\nd", "new\nb\r\nc\nd")]
    [InlineData("a\nb\r\nc\nd", "x\ny\nz\nc\nd", "x|y|z\r\nc\nd")]
    [InlineData("a\nb", "", "")]
    [InlineData("a", "a\nb", "a|b")]
    public void What_replaces_it_keeps_the_breaks_of_the_lines_it_leaves_and_adds_the_files_usual(string had, string written, string made) =>
        Assert.Equal(made.Replace("|", "<eol>", StringComparison.Ordinal), LineEndings.Through(had, written, "<eol>"));

    private static string Made(Random random, int most, string[] breaks) =>
        string.Concat(Enumerable.Range(0, random.Next(most)).Select(_ => random.Next(3) == 0 ? breaks[random.Next(breaks.Length)] : random.Next(3) == 0 ? "b" : "a"));

    private static string Shown(string text) => text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
}
