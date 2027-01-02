using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>A compiler's messages with their types short (#3887): what goes, what two alike keep, and what is no type's name.</summary>
public class ShortNamesTests
{
    private static readonly HashSet<string> Namespaces = new(StringComparer.Ordinal)
    {
        "System", "System.Collections", "System.Collections.Generic", "System.Runtime", "Shop", "Shop.Sales", "Shop.Stock", "Shop.Sales.Old", "Shop.Stock.Old", "TextMate", "TextMate.Grammars",
    };

    [Theory]
    [InlineData("Argument 1: cannot convert from 'System.StringComparer' to 'System.Collections.Generic.IDictionary<System.ReadOnlyMemory<char>, (TextMate.Grammars.BasicScopeAttributes Raw, TextMate.AttributedScopeStack Child)>'",
        "Argument 1: cannot convert from 'StringComparer' to 'IDictionary<ReadOnlyMemory<char>, (BasicScopeAttributes Raw, AttributedScopeStack Child)>'")]
    // A nested type and a member keep what they are in.
    [InlineData("'Shop.Sales.Order.Line' is inaccessible due to its protection level", "'Order.Line' is inaccessible due to its protection level")]
    [InlineData("No overload for 'Shop.Sales.Order.Add(Shop.Stock.Item, int)' takes 1 arguments", "No overload for 'Order.Add(Item, int)' takes 1 arguments")]
    // Two of one name keep what tells them apart, no more.
    [InlineData("Cannot implicitly convert type 'Shop.Sales.Order' to 'Shop.Stock.Order'", "Cannot implicitly convert type 'Sales.Order' to 'Stock.Order'")]
    [InlineData("Cannot implicitly convert type 'Shop.Sales.Old.Order' to 'Shop.Stock.Old.Order'", "Cannot implicitly convert type 'Sales.Old.Order' to 'Stock.Old.Order'")]
    [InlineData("Cannot implicitly convert type 'Order' to 'Shop.Order'", "Cannot implicitly convert type 'Order' to 'Shop.Order'")]
    [InlineData("'Shop.Sales.Order' and 'Shop.Sales.Order' are 'Shop.Stock.Item'", "'Order' and 'Order' are 'Item'")]
    // What is no type's name, or of a namespace nobody knows, is left whole.
    [InlineData("The type or namespace name 'Lost' does not exist in the namespace 'System.Collections.Generic'", "The type or namespace name 'Lost' does not exist in the namespace 'System.Collections.Generic'")]
    [InlineData("The type 'System.Collections.Hashtable' is defined in an assembly that is not referenced: 'System.Runtime.Loader, Version=11.0.0.0, Culture=neutral'",
        "The type 'Hashtable' is defined in an assembly that is not referenced: 'System.Runtime.Loader, Version=11.0.0.0, Culture=neutral'")]
    [InlineData("See https://shop.example/System.String and C:\\System.Text\\System.String", "See https://shop.example/System.String and C:\\System.Text\\System.String")]
    [InlineData("'Elsewhere.Thing' is obsolete", "'Elsewhere.Thing' is obsolete")]
    [InlineData("; expected", "; expected")]
    public void Types_are_without_their_namespaces_and_told_apart_where_two_are_alike(string message, string said) =>
        Assert.Equal(said, ShortNames.Of(message, Namespaces.Contains));
}
