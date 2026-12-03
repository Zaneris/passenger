using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A type's short name, which a step definition, a test, a binding error, XAML's types and the debugger's values and
/// frames are shown by, is its own name whichever spelling of its full name it comes from, a value tuple's as C# writes it.</summary>
public sealed class TypeNamesTests
{
    [Fact]
    public void A_short_name_is_the_types_own_name_in_either_spelling() => Cases.Each<(string fullName, string shown)>(
    [
        ("Shop.Specs.BasketSteps", "BasketSteps"),
        ("Shop.Specs.BasketSteps+Discounts", "Discounts"),
        ("Shop.Specs.BasketSteps.Discounts", "Discounts"),
        ("System.Collections.Generic.List`1", "List`1"),
        ("BasketSteps", "BasketSteps"),
        ("System.Collections.Generic.List<Ledger.Transfer>", "List<Transfer>"),
        ("System.Collections.Generic.Dictionary<string, Ledger.Account>.ValueCollection", "Dictionary<string, Account>.ValueCollection"),
        ("System.Collections.Generic.KeyValuePair<string, Shop.Item>[]", "KeyValuePair<string, Item>[]"),
        ("(int Count, Shop.Item Last)?", "(int Count, Item Last)?"),
        ("System.ValueTuple<int, string>", "(int, string)"),
        ("System.ValueTuple<int, Shop.Item>?", "(int, Item)?"),
        ("System.Collections.Generic.Dictionary<string, System.ValueTuple<int, System.ValueTuple<long, Shop.Item>>[]>", "Dictionary<string, (int, (long, Item))[]>"),
        ("System.ValueTuple<int, int, int, int, int, int, int, System.ValueTuple<string, string>>", "(int, int, int, int, int, int, int, string, string)"),
        ("System.ValueTuple<int, int, int, int, int, int, int, System.ValueTuple<long>>", "(int, int, int, int, int, int, int, long)"),
        ("System.ValueTuple<int>", "ValueTuple<int>"),
        ("Shop.ValueTuple<int, string>", "ValueTuple<int, string>"),
    ], row =>
    {
        (string fullName, string shown) = row;
        
                Assert.True(TypeNames.Short(fullName) == shown, $"{fullName} is shown as {TypeNames.Short(fullName)}, not {shown}: a step, test or binding error names another type");
    });
}
