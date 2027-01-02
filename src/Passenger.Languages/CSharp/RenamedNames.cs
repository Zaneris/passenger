using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Languages.CSharp;

/// <summary>Whether a place in C# may hold a name to rename, read from the syntax alone: a keyword (contextual where it
/// stands as one), <c>var</c>, a number and a comment's words name nothing, but the names a documentation comment refers to.
/// A string's words may name something: a member of a Godot script, which only its reader knows.</summary>
public static class RenamedNames
{
    public static bool MayStandAt(SyntaxNode root, int offset)
    {
        SyntaxToken token = root.FindToken(Math.Clamp(offset, 0, root.FullSpan.End), findInsideTrivia: true);
        return token.Span.Contains(offset) && !SyntaxFacts.IsKeywordKind(token.Kind()) && token.Kind() is not (SyntaxKind.NumericLiteralToken or SyntaxKind.XmlTextLiteralToken)
            && token.Parent is not (XmlNameSyntax or IdentifierNameSyntax { IsVar: true });
    }
}
