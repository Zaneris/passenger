using Passenger.Lsp;

namespace Passenger.UnitTests.Lsp;

/// <summary>Razor's false finding of an attribute given twice is known by the attribute it names, whatever language it is
/// said in, and every true one stays.</summary>
public sealed class ScopeAttributesTests
{
    private static readonly (string Code, string Message, bool Kept)[] Findings =
    [
        ("RZ10007", "The attribute 'b-q7pfljdvge' is used two or more times for this element.", false),
        ("RZ10007", "Das Attribut \"b-13y865ayrz\" wird für dieses Element mehrfach verwendet.", false),
        ("RZ10007", "The attribute 'class' is used two or more times for this element.", true),
        ("RZ10007", "The attribute 'data-b-q7pfljdvge' is used two or more times for this element.", true),
        ("RZ10007", "The attribute 'b-button' is used two or more times for this element.", true),
        ("CS0103", "The name 'b-q7pfljdvge' does not exist in the current context", true),
    ];

    [Fact]
    public void A_scope_attribute_said_to_be_given_twice_is_no_finding() =>
        Cases.Each(Findings, row => Assert.Equal(row.Kept, !ScopeAttributes.IsFalse(row.Code, row.Message)), row => row.Message);
}
