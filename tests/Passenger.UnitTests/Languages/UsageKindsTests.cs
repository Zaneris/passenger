using Microsoft.CodeAnalysis;
using Passenger.Languages.CSharp;

namespace Passenger.UnitTests.Languages;

/// <summary>What a name does where it is used, read from the code around it: a type named where one is written is neither
/// read nor written, a value is read, written or called.</summary>
public sealed class UsageKindsTests
{
    [Fact]
    public void A_type_named_where_one_is_written_is_neither_read_nor_written() => Cases.Each<(string Statement, UsageKind Kind)>(
    [
        ("foreach (X each in all) { }", UsageKind.Other),
        ("foreach (Shop.X each in all) { }", UsageKind.Other),
        ("try { } catch (X) { }", UsageKind.Other),
        ("if (thing is X made) { }", UsageKind.Other),
        ("var made = thing as X;", UsageKind.Other),
        ("(X, int) pair = default;", UsageKind.Other),
        ("X Made() => null;", UsageKind.Other),
        ("X made = new X();", UsageKind.Other),
        ("foreach (var each in X) { }", UsageKind.Read),
        ("return X;", UsageKind.Read),
        ("X = 1;", UsageKind.Write),
        ("(X, b) = (1, 2);", UsageKind.Write),
        ("(b, this.X) = (1, 2);", UsageKind.Write),
        ("(a, (b, X)) = (1, (2, 3));", UsageKind.Write),
        ("foreach ((a, X) in pairs) { }", UsageKind.Write),
        ("(a, b) = (X, 2);", UsageKind.Read),
        ("(a[X], b) = (1, 2);", UsageKind.Read),
        ("X(1);", UsageKind.Invocation),
        ("try { } catch (Exception X) { }", UsageKind.Declaration),
        ("var a = from X in b select 1;", UsageKind.Declaration),
        ("var a = from b in c let X = b select 1;", UsageKind.Declaration),
        ("var a = from b in c select b into X select 1;", UsageKind.Declaration),
    ], row =>
    {
        string code = $"class C {{ object M() {{ {row.Statement} }} }}";
        SyntaxNode root = CSharpParsing.Parse(code).GetRoot();
        Assert.Equal(row.Kind, UsageKinds.Classify(root, [code.IndexOf('X', StringComparison.Ordinal)])[0]);
    });

    /// <summary>A member with no name of its own is declared where the server says it is: an indexer at its this, an operator
    /// at its sign, a constructor at its type's name.</summary>
    [Fact]
    public void A_member_with_no_name_of_its_own_is_declared_where_the_server_says_it_is()
    {
        const string Code = "class C { C() { } int this[int at] => this.GetHashCode(); public static C operator +(C a, C b) => a; }";
        SyntaxNode root = CSharpParsing.Parse(Code).GetRoot(TestContext.Current.CancellationToken);
        Assert.Equal([UsageKind.Declaration, UsageKind.Declaration, UsageKind.Other, UsageKind.Declaration],
            UsageKinds.Classify(root, [Code.IndexOf("C()", StringComparison.Ordinal), Code.IndexOf("this[", StringComparison.Ordinal), Code.IndexOf("this.", StringComparison.Ordinal),
                Code.IndexOf('+', StringComparison.Ordinal)]));
    }
}
