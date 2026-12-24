using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Languages.CSharp;

/// <summary>The lines of a C# file that begin inside a string running over lines (a verbatim or raw string, interpolated
/// or not, UTF-8 or not), whose leading whitespace is the string's own text: a raw string's closing line among them, which
/// its lines' whitespace must go on matching, and those of the branches a preprocessor condition leaves out, whose strings
/// are the program's once it is defined. By the editor's line numbers in the text the syntax was read from.</summary>
public static class StringLines
{
    public static IReadOnlySet<int> Of(SyntaxNode root, TextSnapshot text) => Of(root, text, root.FullSpan, raw: true);

    /// <summary>What the lines of a block pasted from one offset to another keep of their white space as it came: all of it where
    /// one begins inside a verbatim string, or is a preprocessor's directive at the left edge but a region's; what a raw string's
    /// has past the string's shared indentation, its closing line's, which goes with the block, so what it holds is the same.</summary>
    public static PastedStrings Pasted(SyntaxNode root, TextSnapshot text, int start, int end)
    {
        TextSpan within = TextSpan.FromBounds(start, end);
        int first = text.GetLineFromOffset(start);
        int last = text.GetLineFromOffset(end);
        HashSet<int> kept = Of(root, text, within, raw: false);
        Dictionary<int, int> own = [];
        bool inText = false;
        foreach (TextSpan raw in root.DescendantNodesAndTokens(within).Where(IsRaw).Select(part => part.Span))
        {
            if (raw.Start < within.Start)
            {
                inText |= raw.End > within.Start && !kept.Contains(first);
                continue;
            }
            LineSpan closing = text.GetLine(text.GetLineFromOffset(raw.End));
            string shared = text.GetText(closing.Start, TextNavigation.IndentEnd(text, closing) - closing.Start);
            HashSet<int> lines = [];
            Inside(raw, text, lines);
            foreach (int line in lines)
            {
                string content = text.GetLineText(line);
                bool blank = string.IsNullOrWhiteSpace(content);
                if (content.StartsWith(shared, StringComparison.Ordinal) || (blank && shared.StartsWith(content, StringComparison.Ordinal)))
                {
                    own[line] = Math.Min(content.Length, shared.Length);
                }
            }
        }
        for (int line = first; line <= last; line++)
        {
            LineSpan at = text.GetLine(line);
            if (at.Length > 0 && text[at.Start] == '#' && text.GetLineText(line).TrimStart('#', ' ') is var word && !word.StartsWith("region", StringComparison.Ordinal)
                && !word.StartsWith("endregion", StringComparison.Ordinal))
            {
                kept.Add(line);
            }
        }
        foreach (int line in kept)
        {
            own[line] = 0;
        }
        return new PastedStrings(own, inText);
    }

    private static bool IsRaw(SyntaxNodeOrToken part) => part.IsToken
        ? part.Kind() is SyntaxKind.MultiLineRawStringLiteralToken or SyntaxKind.Utf8MultiLineRawStringLiteralToken
        : part.AsNode() is InterpolatedStringExpressionSyntax interpolated && interpolated.StringStartToken.IsKind(SyntaxKind.InterpolatedMultiLineRawStringStartToken);

    private static HashSet<int> Of(SyntaxNode root, TextSnapshot text, TextSpan within, bool raw)
    {
        HashSet<int> lines = [];
        foreach (SyntaxNodeOrToken part in root.DescendantNodesAndTokens(within))
        {
            bool spans = part.IsToken
                ? part.AsToken() is var token && token.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.Utf8StringLiteralToken && token.Text.StartsWith('@')
                : part.AsNode() is InterpolatedStringExpressionSyntax interpolated && interpolated.StringStartToken.IsKind(SyntaxKind.InterpolatedVerbatimStringStartToken);
            if (spans || (raw && IsRaw(part)))
            {
                Inside(part.Span, text, lines);
            }
        }
        InBranchesLeftOut(root, text, within, lines);
        return lines;
    }

    /// <summary>The strings of each run of text left out, read by the lexer alone as no parse reads them: a directive it meets
    /// leaves out a branch of its own, read in its turn, so both ways of every condition are read. A string left open by the
    /// run's end runs to it, and a token over lines can be nothing but a string.</summary>
    private static void InBranchesLeftOut(SyntaxNode root, TextSnapshot text, TextSpan within, HashSet<int> lines)
    {
        CSharpParseOptions? options = root.SyntaxTree.Options as CSharpParseOptions;
        Stack<TextSpan> unread = new(LeftOut(root.DescendantTrivia(within)));
        while (unread.TryPop(out TextSpan run))
        {
            foreach (SyntaxToken token in DeepText.Read(run.Length, () => SyntaxFactory.ParseTokens(text.GetText(run.Start, run.Length), initialTokenPosition: run.Start, options: options).ToList()))
            {
                Inside(token.Span, text, lines);
                foreach (TextSpan deeper in LeftOut(token.LeadingTrivia))
                {
                    unread.Push(deeper);
                }
            }
        }
    }

    /// <summary>Each run of text a condition left out, the directives of conditions inside it with it: a line like one inside a
    /// string left out is taken for one, and a run read whole reads it as the string's.</summary>
    private static IEnumerable<TextSpan> LeftOut(IEnumerable<SyntaxTrivia> trivia)
    {
        int start = -1;
        int end = -1;
        foreach (SyntaxTrivia part in trivia)
        {
            if (part.IsKind(SyntaxKind.DisabledTextTrivia) || part.GetStructure() is DirectiveTriviaSyntax { IsActive: false })
            {
                start = start < 0 ? part.FullSpan.Start : start;
                end = part.FullSpan.End;
            }
            else if (part.IsDirective && start >= 0)
            {
                yield return TextSpan.FromBounds(start, end);
                start = -1;
            }
        }
        if (start >= 0)
        {
            yield return TextSpan.FromBounds(start, end);
        }
    }

    /// <summary>The lines starting after a span's start and before its end.</summary>
    private static void Inside(TextSpan span, TextSnapshot text, HashSet<int> lines)
    {
        for (int line = text.GetLineFromOffset(span.Start) + 1; line < text.LineCount && text.GetLineStart(line) < span.End; line++)
        {
            lines.Add(line);
        }
    }
}
