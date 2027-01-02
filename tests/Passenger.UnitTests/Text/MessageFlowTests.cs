using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>A program's message written across lines, as a card shows it (<see cref="MessageFlow"/>).</summary>
public class MessageFlowTests
{
    /// <summary>A break inside a sentence reads as a space, and one after a sentence's end keeps its line and indent.</summary>
    [Fact]
    public void A_message_flows_across_its_breaks_inside_a_sentence() => Cases.Each<(string Message, string Flowed)>(
    [
        ("This expression was expected to have type\n    'int'    \nbut here has type\n    'string'    ", "This expression was expected to have type 'int' but here has type 'string'"),
        ("Type 'A' is not assignable to type 'B'.\r\n  Property 'x' is missing in type 'A'.", "Type 'A' is not assignable to type 'B'.\n  Property 'x' is missing in type 'A'."),
        ("The name 'x' does not exist in the current context", "The name 'x' does not exist in the current context"),
    ], row => Assert.Equal(row.Flowed, MessageFlow.Of(row.Message)));
}
