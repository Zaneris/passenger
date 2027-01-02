using Passenger.Core;
using Passenger.Text;

namespace Passenger.UnitTests.Text;

public class WordSearchTests
{
    [Fact]
    public void A_search_in_everyday_words_passes_over_the_little_ones_and_tells_how_near_a_text_comes()
    {
        const string wrap = "Editor Soft-wrap these files soft wrap word wrap long lines перенос строк отступы 自动换行 折り返し";
        foreach ((string typed, bool finds, int near) in (ReadOnlySpan<(string, bool, int)>)
        [
            ("word wrap", true, 2), ("turn WORD wrap off", true, 2), ("off", false, 0), ("", true, 0),
            ("wrap zebra", false, 1), ("wrap zebra quagga", false, 0), ("lining", false, 0), ("отступами", false, 1), ("ord", true, 0),
            ("自动换行设置", false, 3), ("设置颜色", false, 0),
        ])
        {
            WordSearch search = new(typed, "turn off выключить");
            Assert.Equal((typed, finds, near), (typed, search.Finds(WordsMatch.Folded(wrap)), search.Near(WordsMatch.Folded(wrap))));
        }
    }
}
