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
        ("X(1);", UsageKind.Invocation),
    ], row =>
    {
        string code = $"class C {{ object M() {{ {row.Statement} }} }}";
        SyntaxNode root = CSharpParsing.Parse(code).GetRoot();
        Assert.Equal(row.Kind, UsageKinds.Classify(root, [code.IndexOf('X', StringComparison.Ordinal)])[0]);
    });
}
