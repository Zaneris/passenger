using Passenger.Core;

namespace Passenger.UnitTests.Text;

public class TypedWordsTests
{
    [Fact]
    public void A_filter_finds_a_row_that_holds_each_word_typed_in_any_of_its_words_whatever_the_case_and_accents()
    {
        foreach ((string? typed, bool fits) in (ReadOnlySpan<(string?, bool)>)
        [
            (null, true), ("  ", true), ("cart", true), ("CART adds", true), ("adds cart", true), ("cart  \t shop", true), ("cart zebra", false), ("cartadds", false),
            ("resume", true), ("RÉSUMÉ", true), ("resumes", false),
        ])
        {
            Assert.Equal((typed, fits), (typed, TypedWords.Of(typed).Fit("CartTests", null, "Adds_a_line", "src/Shop/Résumé.cs")));
        }
        Assert.Same(TypedWords.Of("cart adds"), TypedWords.Of("cart adds"));
    }

    [Fact]
    public void A_trees_row_is_found_by_its_name_with_those_above_it()
    {
        TypedWords typed = TypedWords.Of("shop orders");
        TypedWords under = typed.Under("Shop");
        Assert.Equal(["orders"], under.Words);
        Assert.True(under.Under("Orders").IsEmpty && typed.HoldsAny("Orders") && !typed.HoldsAny("Products"));
        Assert.Same(typed, typed.Under("Warehouse"));
    }
}
