using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>An expression looked for among the rows a past stop holds, with no question of the program, whose values have moved
/// on since: a name of the frame's values, this's member by its bare name, and from there each member and element by the names
/// their rows have. A row it isn't sure of is never given. <paramref name="members"/> gives the rows a row's reference names;
/// <paramref name="declared"/> the names the frame's method declares, null where they aren't known, as a bare name is this's
/// member only where the method surely declares none of that name.</summary>
public sealed class HeldRows(IReadOnlyList<DapVariable> rows, Func<int, IReadOnlyList<DapVariable>> members, IReadOnlySet<string>? declared, bool visualBasic)
{
    private const string This = "this";

    /// <summary>Why the members a name was last looked for among were not read, where that stood in its way; null otherwise.</summary>
    public Words? Unread { get; private set; }

    /// <summary>Whether an expression is names, members and elements at constant places alone, which rows can hold: any other
    /// takes code to work out.</summary>
    public static bool Takes(string expression, out ExpressionSyntax parsed)
    {
        parsed = SyntaxFactory.ParseExpression(expression);
        return !parsed.ContainsDiagnostics && parsed.FullSpan.Length == expression.Length && Takes(parsed);
    }

    private static bool Takes(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax or ThisExpressionSyntax => true,
        ParenthesizedExpressionSyntax inner => Takes(inner.Expression),
        PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } sure => Takes(sure.Operand),
        MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression, Name: IdentifierNameSyntax } member => Takes(member.Expression),
        ElementAccessExpressionSyntax element => Takes(element.Expression) && element.ArgumentList.Arguments.All(a => PlaceOf(a) is not null),
        _ => false,
    };

    /// <summary>The row an expression names; null for one no row, or no one row, surely is.</summary>
    public DapVariable? Find(ExpressionSyntax expression)
    {
        switch (expression)
        {
            case ParenthesizedExpressionSyntax inner:
                return Find(inner.Expression);
            case PostfixUnaryExpressionSyntax sure:
                return Find(sure.Operand);
            case ThisExpressionSyntax:
                return Named(rows, This);
            case IdentifierNameSyntax { Identifier.ValueText: var name }:
                return visualBasic && Same(name, VisualBasicNames.Local(This)) ? Named(rows, This)
                    : Named(rows, name) ?? (declared?.Contains(name) == false && Named(rows, This) is { } own ? Member(own, name) : null);
            case MemberAccessExpressionSyntax member:
                return Find(member.Expression) is { } owner ? Member(owner, member.Name.Identifier.ValueText) : null;
            case ElementAccessExpressionSyntax element:
                return Find(element.Expression) is { } held ? Member(held, $"[{string.Join(", ", element.ArgumentList.Arguments.Select(PlaceOf))}]") : null;
            default:
                return null;
        }
    }

    private static string? PlaceOf(ArgumentSyntax argument) =>
        argument.Expression is LiteralExpressionSyntax { Token.Value: int place } ? place.ToString(CultureInfo.InvariantCulture) : null;

    private DapVariable? Member(DapVariable owner, string name)
    {
        IReadOnlyList<DapVariable> held = owner.VariablesReference > 0 ? members(owner.VariablesReference) : [];
        if (Named(held, name) is { } found)
        {
            return found;
        }
        // An array's elements stand under rows of a hundred each.
        foreach (DapVariable group in held.Where(m => m.VariablesReference > 0 && m.Name.StartsWith('[') && m.PresentationHint?.Kind == PresentationHintKinds.Virtual))
        {
            if (Named(members(group.VariablesReference), name) is { } within)
            {
                return within;
            }
        }
        Unread = held is [{ NameWords.Key: nameof(DebuggerWords.NotReadRow) } why] ? why.ValueWords?.Said : null;
        return null;
    }

    /// <summary>The one row of a name; null for none, or for several (a member its base type hides), which the name alone doesn't tell.</summary>
    private DapVariable? Named(IReadOnlyList<DapVariable> among, string name) =>
        among.Where(row => Same(row.Name, name)).Take(2).ToList() is [var only] ? only : null;

    private bool Same(string one, string other) => one.Equals(other, visualBasic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
