using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Debugger.Recorder;

/// <summary>A value as a recording or the live program holds it, to tell whether another is the same: its text, where the text
/// says all of it (a number, a string copied whole, null); the object it refers to, by its address, which names it only until
/// the next collection; or a struct's bytes. None of them for one not known.</summary>
internal readonly record struct SeenValue(string? Text, ulong? Reference, byte[]? Bits, uint Collections)
{
    /// <summary>A value that isn't known.</summary>
    public static SeenValue Unknown => default;

    public bool IsKnown => Text is not null || Reference is not null || Bits is not null;

    /// <summary>Whether two readings are of the same value; null where nothing says: one isn't known, or a collection came
    /// between two that only an address tells apart.</summary>
    public static bool? Same(SeenValue one, SeenValue other)
    {
        if (one.Text is { } text && other.Text is { } otherText)
        {
            return text == otherText;
        }
        if (one.Reference is ulong at && other.Reference is ulong otherAt)
        {
            return at == 0 || otherAt == 0 ? at == otherAt : one.Collections == other.Collections ? at == otherAt : null;
        }
        return one.Bits is { } bits && other.Bits is { } otherBits && one.Collections == other.Collections ? bits.AsSpan().SequenceEqual(otherBits) : null;
    }
}

/// <summary>A recorded moment that says what the value was, by its number.</summary>
internal readonly record struct Sighting(int Moment, SeenValue Value);

/// <summary>Where a value last changed, as a recording tells it: the newest moment that saw another value, and the oldest since
/// that saw the one it has. Both null where no moment saw it; the first null where none saw another.</summary>
internal readonly record struct LastChange(Sighting? Was, Sighting? Since)
{
    /// <summary>The last change of a value that is <paramref name="now"/>, from what older moments saw of it, the newest first. A
    /// moment that can't be told from it either way says nothing, and is passed over.</summary>
    public static LastChange Find(SeenValue now, IEnumerable<Sighting> newestFirst)
    {
        Sighting? since = null;
        foreach (Sighting seen in newestFirst)
        {
            switch (SeenValue.Same(now, seen.Value))
            {
                case true:
                    since = seen;
                    break;
                case false:
                    return new LastChange(seen, since);
                default:
                    break;
            }
        }
        return new LastChange(null, since);
    }

    /// <summary>The names an expression reaches a value by, its root first (this, order, Total): of fields and nothing else, so
    /// reading them runs no code. Null for any other expression.</summary>
    public static IReadOnlyList<string>? PathOf(string expression)
    {
        // As long as a path a person asks about; what is longer is no path.
        if (expression.Length is 0 or > 500)
        {
            return null;
        }
        List<string> names = [];
        ExpressionSyntax at = SyntaxFactory.ParseExpression(expression);
        if (at.ContainsDiagnostics || at.FullSpan.Length != expression.Length)
        {
            return null;
        }
        while (true)
        {
            switch (at)
            {
                case ParenthesizedExpressionSyntax inside:
                    at = inside.Expression;
                    break;
                case CastExpressionSyntax cast:
                    at = cast.Expression;
                    break;
                case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } sure:
                    at = sure.Operand;
                    break;
                case MemberAccessExpressionSyntax { Name: IdentifierNameSyntax member, RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } access:
                    names.Add(member.Identifier.ValueText);
                    at = access.Expression;
                    break;
                case IdentifierNameSyntax root:
                    names.Add(root.Identifier.ValueText);
                    names.Reverse();
                    return names;
                case ThisExpressionSyntax:
                    names.Add("this");
                    names.Reverse();
                    return names;
                default:
                    return null;
            }
        }
    }
}
