using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.CSharp;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Languages;

/// <summary>The usings a project's kept types offer for the name at a caret before the project has compiled
/// (ImportableNames): only for a name in a place only a type takes that nothing in scope names, never where the file, its
/// namespace, a global using, an alias, a declaration of its own or a type parameter may already give it a type.</summary>
public sealed class ImportableNamesTests
{
    private static readonly ImportableNames Kept = new(new Importables("App.csproj", ["System"], ["Clock"], false, ["Enumerator"],
    [
        new ImportableNamespace(string.Empty, ["Program"]),
        new ImportableNamespace("System", ["String", "ObsoleteAttribute"]),
        new ImportableNamespace("System.Text", ["StringBuilder", "Encoding"]),
        new ImportableNamespace("System.Collections.Generic", ["List`1", "Dictionary`2"]),
        new ImportableNamespace("Shop.Orders", ["Order", "Basket"]),
        new ImportableNamespace("Shop.Billing", ["Order", "Invoice"]),
        new ImportableNamespace("Shop", ["Store", "TrackedAttribute"]),
    ]));

    [Fact]
    public void A_name_nothing_in_scope_gives_a_type_is_offered_the_usings_of_the_namespaces_holding_it() => Cases.Each(
        ((string Code, string[] Usings)[])
        [
            ("class C { $StringBuilder text = new(); }", ["System.Text"]),
            ("class C { void M() { var made = new $StringBuilder(); } }", ["System.Text"]),
            ("class C { $List<int> items; }", ["System.Collections.Generic"]),
            ("class C { $Order order; }", ["Shop.Billing", "Shop.Orders"]),
            ("class C { $Encoding<int> wrong; }", []),
            ("using System.Text;\nclass C { $StringBuilder text; }", []),
            ("namespace Shop.Orders { class C { $Basket basket; } }", []),
            ("namespace Shop.Orders.Pricing;\nclass C { $Store store; }", []),
            ("class C { $String name; }", []),
            ("class C { $Clock clock; }", []),
            ("class C { $Enumerator each; }", []),
            ("class C<Order> { $Order order; }", []),
            ("class C { $Invoice invoice; }\nclass Invoice { }", []),
            ("using static System.Math;\nclass C { $Encoding encoding; }", []),
            ("class C { System.Text.$StringBuilder text; }", []),
            ("class C { void M() { $StringBuilder.Equals(1, 2); } }", []),
            ("[$Tracked] class C { }", ["Shop"]),
            ("[$Obsolete] class C { }", []),
            ("class C { $Program program; }", []),
        ],
        row =>
        {
            int caret = row.Code.IndexOf('$');
            Microsoft.CodeAnalysis.SyntaxNode root = CSharpSyntaxTree.ParseText(row.Code.Remove(caret, 1)).GetRoot(TestContext.Current.CancellationToken);
            Assert.Equal(row.Usings, Kept.UsingsAt(root, caret));
        },
        row => row.Code);
}
