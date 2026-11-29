using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>Classifies physical C# lines using comment trivia, so a comment marker in a string stays code.</summary>
internal static class SourceLineCounts
{
    internal static PhysicalLines Count(SourceText text, SyntaxNode? root, CancellationToken cancel)
    {
        List<TextSpan> comments = [];
        if (root is not null)
        {
            AddComments(root, 0, comments, cancel);
        }
        int next = 0;
        long code = 0, comment = 0, blank = 0;
        foreach (TextLine line in text.Lines)
        {
            cancel.ThrowIfCancellationRequested();
            // SourceText leaves an empty editor line after a terminal line break.
            if (line.Start == text.Length)
            {
                break;
            }
            if (HasCode(text, line.Span, comments, ref next, out bool hasComment))
            {
                code++;
            }
            else if (hasComment)
            {
                comment++;
            }
            else
            {
                blank++;
            }
        }
        return new(code, comment, blank);
    }

    private static bool HasCode(SourceText text, TextSpan line, List<TextSpan> comments, ref int next, out bool hasComment)
    {
        hasComment = false;
        for (int at = line.Start; at < line.End;)
        {
            if (char.IsWhiteSpace(text[at]))
            {
                at++;
                continue;
            }
            while (next < comments.Count && comments[next].End <= at)
            {
                next++;
            }
            if (next == comments.Count || comments[next].Start > at)
            {
                return true;
            }
            hasComment = true;
            at = comments[next].End;
        }
        return false;
    }

    private static void AddComments(SyntaxNode root, int offset, List<TextSpan> comments, CancellationToken cancel)
    {
        foreach (SyntaxTrivia trivia in root.DescendantTrivia())
        {
            cancel.ThrowIfCancellationRequested();
            switch (trivia.Kind())
            {
                case SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
                    or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia:
                    comments.Add(new TextSpan(offset + trivia.FullSpan.Start, trivia.FullSpan.Length));
                    break;
                case SyntaxKind.DisabledTextTrivia:
                    // Inactive source still has physical lines. Parse the disabled fragment to recognize its comments.
                    AddComments(CSharpSyntaxTree.ParseText(trivia.ToString(), cancellationToken: cancel).GetRoot(cancel), offset + trivia.SpanStart, comments, cancel);
                    break;
            }
        }
    }
}
