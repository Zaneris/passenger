using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>What Replace writes for each match: a regex's \n, \t and \\ a line break, a tab and a backslash, as .NET's own
/// replacement syntax does not read them, its groups as before; every line break a replacement makes the text's own; the
/// matches a search keeps about a place each filled as it stands among the whole text's.</summary>
public sealed class ReplacementTests
{
    [Fact]
    public void Replace_writes_a_regexs_escapes_as_their_characters() => Cases.All(
        ("A regex replacements backslash n t and backslash are a line break a tab and a backslash its groups as dotnet fills them", A_regex_replacements_backslash_n_t_and_backslash_are_a_line_break_a_tab_and_a_backslash_its_groups_as_dotnet_fills_them),
        ("A line break a replacement makes is written as the texts own regex or plain", A_line_break_a_replacement_makes_is_written_as_the_texts_own_regex_or_plain),
        ("A search kept about a place holds the matches either side of it and fills each as among them all", A_search_kept_about_a_place_holds_the_matches_either_side_of_it_and_fills_each_as_among_them_all));

    private void A_regex_replacements_backslash_n_t_and_backslash_are_a_line_break_a_tab_and_a_backslash_its_groups_as_dotnet_fills_them()
    {
        SearchResult found = TextSearch.FindAll(TextSnapshot.From("ab,cd\n"), new SearchQuery(@"(\w+),(\w+)", Regex: true), TextSearch.AtOnce);

        Assert.Equal(["cd\n\tab\\x \\d $9"], found.Replacements(@"$2\n\t$1\\x \d $9").Select(e => e.Text));
    }

    private void A_line_break_a_replacement_makes_is_written_as_the_texts_own_regex_or_plain()
    {
        TextSnapshot crlf = TextSnapshot.From("one,two\r\nthree\r\n");

        SearchResult regex = TextSearch.FindAll(crlf, new SearchQuery(",", Regex: true), TextSearch.AtOnce);
        SearchResult plain = TextSearch.FindAll(crlf, new SearchQuery(","), TextSearch.AtOnce);

        Assert.Equal(["\r\n"], regex.Replacements(@"\n").Select(e => e.Text));
        Assert.Equal(["\r\nand\r\n"], plain.Replacements("\nand\n").Select(e => e.Text));
        Assert.Equal(crlf.Length - 1 + "\r\nand\r\n".Length, plain.ReplacedLength("\nand\n"));
        Assert.Equal(@"\n", plain.Replacement(0, @"\n"));
    }

    /// <summary>Past its limit, a search about a place keeps the latest matches before it, at most half, and those from it
    /// on, counting those it passed; a regex whose matches are found again by walking them (\G) fills a kept one's groups
    /// as the match it is among the whole text's.</summary>
    private void A_search_kept_about_a_place_holds_the_matches_either_side_of_it_and_fills_each_as_among_them_all()
    {
        TextSnapshot text = TextSnapshot.From("a0 a1 a2 a3 a4 a5 a6 a7 a8 a9");
        SearchResult plain = TextSearch.FindAll(text, new SearchQuery("a"), TextSearch.AtOnce, 4, near: 18);
        Assert.Equal(("12 15 18 21", 4, true), (Starts(plain), plain.Before, plain.Truncated));
        SearchResult walked = TextSearch.FindAll(text, new SearchQuery(@"\Ga(\d) ?", Regex: true), TextSearch.AtOnce, 4, near: 18);
        Assert.Equal(("<4>", 4), (walked.Replacement(0, "<$1>"), walked.Before));
        SearchResult first = TextSearch.FindAll(text, new SearchQuery("a"), TextSearch.AtOnce, 4);
        Assert.Equal(("0 3 6 9", 0, true), (Starts(first), first.Before, first.Truncated));
        SearchResult last = TextSearch.FindAll(text, new SearchQuery("a"), TextSearch.AtOnce, 4, near: text.Length);
        Assert.Equal(("18 21 24 27", 6, false), (Starts(last), last.Before, last.Truncated));
    }

    private static string Starts(SearchResult found) => string.Join(' ', found.Matches.Select(m => m.Start));
}
