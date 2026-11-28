using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Text;

namespace Passenger.Languages.CSharp;

/// <summary>Where a character just typed in C# is one to format around, read from the file's syntax: a ';' that is the
/// code's own and ends a statement or a declaration, never one of a for loop's header, or a '}' that is the code's own and
/// closes a block, a type or an initializer, never an interpolation's; one in a string, a comment or a directive is
/// none.</summary>
public static class TypedFormatting
{
    /// <summary>Whether the character before <paramref name="caret"/>, just typed as <paramref name="typed"/>, is one to
    /// format around.</summary>
    public static bool Formats(ParsedText syntax, int caret, char typed)
    {
        int at = caret - 1;
        if (typed is not (';' or '}') || at < 0 || caret > syntax.Root.FullSpan.End || syntax.Text[at] != typed)
        {
            return false;
        }
        SyntaxToken token = syntax.Root.FindToken(at);
        if (token.IsMissing || token.SpanStart != at || token.Span.Length != 1)
        {
            return false;
        }
        return typed == ';'
            ? token.IsKind(SyntaxKind.SemicolonToken) && token.Parent is not ForStatementSyntax
            : token.IsKind(SyntaxKind.CloseBraceToken) && token.Parent is not InterpolationSyntax;
    }

    /// <summary>Whether <paramref name="caret"/> stands on a line of its own between a '{' and the '}' that closes it, the
    /// code's own pair (a block's, a type's, an initializer's, never an interpolation's) with nothing but white space
    /// between them: a block a line break just opened, to lay out.</summary>
    public static bool OpensBlock(ParsedText syntax, int caret)
    {
        if (caret <= 0 || caret >= syntax.Root.FullSpan.End)
        {
            return false;
        }
        SyntaxToken closer = syntax.Root.FindToken(caret);
        SyntaxToken opener = closer.GetPreviousToken();
        if (!closer.IsKind(SyntaxKind.CloseBraceToken) || !opener.IsKind(SyntaxKind.OpenBraceToken) || closer.IsMissing || opener.IsMissing
            || opener.Parent is InterpolationSyntax || opener.Parent != closer.Parent || caret <= opener.Span.End || caret > closer.SpanStart)
        {
            return false;
        }
        for (int at = opener.Span.End; at < closer.SpanStart; at++)
        {
            if (!char.IsWhiteSpace(syntax.Text[at]))
            {
                return false;
            }
        }
        return syntax.Text.GetLineFromOffset(opener.SpanStart) < syntax.Text.GetLineFromOffset(caret)
            && syntax.Text.GetLineFromOffset(caret) < syntax.Text.GetLineFromOffset(closer.SpanStart);
    }

    /// <summary>The indentation the line of <paramref name="caret"/> takes after a line break ended the line above it, read
    /// from the code: a level in from a statement's own where the break goes on a statement its first line left unfinished
    /// (a chain's continuation), back to a statement's own after the ';' that ends it on a later line than it began (a
    /// chain's, an if's embedded statement's). Null where Enter's indentation stays: in or after a broken token, a string, a comment or a directive,
    /// after a '{' or a bracket, before a block or an embedded statement (an if's, a lambda's), or anywhere else.</summary>
    public static string? LineBreakIndent(ParsedText syntax, int caret, IndentOptions indent)
    {
        TextSnapshot text = syntax.Text;
        if (caret <= 0 || caret > syntax.Root.FullSpan.End || caret > text.Length)
        {
            return null;
        }
        int line = text.GetLineFromOffset(caret);
        if (line == 0)
        {
            return null;
        }
        int lineStart = text.GetLine(line).Start;
        SyntaxToken at = syntax.Root.FindToken(lineStart);
        if (at.SpanStart < lineStart && lineStart < at.Span.End || InCommentOrDirective(syntax.Root, lineStart))
        {
            return null;
        }
        SyntaxToken before = at.SpanStart >= lineStart ? at.GetPreviousToken() : at;
        if (before.IsKind(SyntaxKind.None) || before.IsMissing || before.ContainsDiagnostics || text.GetLineFromOffset(before.Span.End) != line - 1)
        {
            return null;
        }
        SyntaxNode? anchor = before.IsKind(SyntaxKind.SemicolonToken) ? Ended(before) : Unfinished(before);
        if (anchor is null)
        {
            return null;
        }
        SyntaxToken first = anchor.GetFirstToken();
        LineSpan anchorLine = text.GetLine(text.GetLineFromOffset(first.SpanStart));
        int anchorIndentEnd = TextNavigation.IndentEnd(text, anchorLine);
        if (first.SpanStart != anchorIndentEnd)
        {
            return null;
        }
        string anchorIndent = text.GetText(anchorLine.Start, anchorIndentEnd - anchorLine.Start);
        if (before.IsKind(SyntaxKind.SemicolonToken))
        {
            return anchorLine.Line < line - 1 ? anchorIndent : null;
        }
        return anchorLine.Line == line - 1 ? anchorIndent + indent.Unit : null;
    }

    /// <summary>The outermost statement or declaration the ';' <paramref name="semicolon"/> ends, its last token; null where
    /// it ends none (a for loop's header's).</summary>
    private static SyntaxNode? Ended(SyntaxToken semicolon)
    {
        SyntaxNode? ended = null;
        for (SyntaxNode? node = semicolon.Parent; node is not null && node.GetLastToken(includeZeroWidth: true) == semicolon; node = node.Parent)
        {
            if (node is StatementSyntax and not BlockSyntax or MemberDeclarationSyntax and not BaseNamespaceDeclarationSyntax)
            {
                ended = node;
            }
        }
        return ended;
    }

    /// <summary>The innermost statement <paramref name="token"/> stands in and leaves unfinished, where what follows it goes
    /// on that statement's own code; null after a '{', a bracket or a lambda's '=>' (Enter's own indentation), at a label, where the token
    /// ends its statement, or where a block or another statement begins next (an if's, a loop's, a lambda's body).</summary>
    private static StatementSyntax? Unfinished(SyntaxToken token)
    {
        if (token.Kind() is SyntaxKind.OpenBraceToken or SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken or SyntaxKind.EqualsGreaterThanToken
            || token.Parent?.FirstAncestorOrSelf<StatementSyntax>(s => s is not BlockSyntax) is not { } statement
            || statement is LabeledStatementSyntax || statement.GetLastToken(includeZeroWidth: true) == token)
        {
            return null;
        }
        SyntaxToken next = token.GetNextToken(includeZeroWidth: true);
        if (next.Parent?.FirstAncestorOrSelf<StatementSyntax>() is { } inner && inner != statement
            && inner.GetFirstToken(includeZeroWidth: true) == next && inner.Ancestors().Contains(statement))
        {
            return null;
        }
        return statement;
    }

    /// <summary>Whether <paramref name="position"/> stands in a comment, a directive or a branch left out.</summary>
    private static bool InCommentOrDirective(SyntaxNode root, int position)
    {
        foreach (int at in (int[])[position, position - 1])
        {
            if (at < 0)
            {
                continue;
            }
            SyntaxTrivia trivia = root.FindTrivia(at);
            if (trivia.Span.Contains(at) && (trivia.IsDirective || trivia.Kind() is SyntaxKind.MultiLineCommentTrivia or SyntaxKind.SingleLineCommentTrivia
                or SyntaxKind.MultiLineDocumentationCommentTrivia or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.DisabledTextTrivia))
            {
                return true;
            }
        }
        return false;
    }
}
