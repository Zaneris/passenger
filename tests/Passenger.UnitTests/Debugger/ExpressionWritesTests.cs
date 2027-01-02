using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>Which expressions may change a local, whose lines are then told up to there alone: all that can, and none of the
/// comparisons a breakpoint's condition is.</summary>
public sealed class ExpressionWritesTests
{
    [Theory]
    [InlineData("n = 3", true)]
    [InlineData("n += 3", true)]
    [InlineData("name ??= other", true)]
    [InlineData("n++ > 2", true)]
    [InlineData("--n", true)]
    [InlineData("int.TryParse(text, out n)", true)]
    [InlineData("Swap(ref n, 2)", true)]
    [InlineData("Set(&n)", true)]
    [InlineData("$\"{n = 3}\"", true)]
    [InlineData("text == \"a=b\"", false)]
    [InlineData("n <= 3 && n >= 1 && n != 2", false)]
    [InlineData("items.Any(each => each == n)", false)]
    [InlineData("(flags & mask) == 0 && c != '='", false)]
    [InlineData("a - -b + +c", false)]
    [InlineData("new Pair { A = n }.A", false)]
    [InlineData("pair with { A = n }", false)]
    [InlineData("new Pair { A = (n = 5) }.A", true)]
    [InlineData("new[] { n = 5 }", true)]
    [InlineData("new List<int> { (n = 5) }", true)]
    [InlineData("$\"{n} of {total}\"", false)]
    public void An_expression_writes_only_where_it_assigns(string expression, bool writes) => Assert.Equal(writes, new ExpressionWrites().May(expression));

    /// <summary>One nested past what the parser reads, which reading would end the debugger, is evaluated by nothing.</summary>
    [Fact]
    public void An_expression_nested_too_deeply_to_read_writes_nothing()
    {
        string deep = string.Concat(Enumerable.Repeat("$\"{", 5_000)) + "n = 1" + string.Concat(Enumerable.Repeat("}\"", 5_000));
        Assert.False(new ExpressionWrites().May(deep));
    }
}
