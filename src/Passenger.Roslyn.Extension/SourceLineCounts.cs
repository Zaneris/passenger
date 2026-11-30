using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>Classifies physical C# lines using comment trivia, so a comment marker in a string stays code.</summary>
internal static class SourceLineCounts
{
    internal static PhysicalLines Count(SourceText text, SyntaxNode? root, CancellationToken cancel)
    {
        List<TextSpan> comments = [];
        if (root is not null)
        {
            AddComments(text, root, comments, cancel);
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

    private static void AddComments(SourceText text, SyntaxNode root, List<TextSpan> comments, CancellationToken cancel)
    {
        Stack<TextSpan> inactive = new();
        Read(root.DescendantTrivia());
        CSharpParseOptions? options = root.SyntaxTree.Options as CSharpParseOptions;
        while (inactive.TryPop(out TextSpan span))
        {
            cancel.ThrowIfCancellationRequested();
            string fragment = text.ToString(span);
            DeepText.Read(span.Length, () =>
            {
                foreach (SyntaxToken token in SyntaxFactory.ParseTokens(fragment, initialTokenPosition: span.Start, options: options))
                {
                    cancel.ThrowIfCancellationRequested();
                    Read(token.LeadingTrivia);
                    Read(token.TrailingTrivia);
                }
                return true;
            });
        }
        comments.Sort((left, right) => left.Start.CompareTo(right.Start));

        void Read(IEnumerable<SyntaxTrivia> trivia)
        {
            foreach (SyntaxTrivia part in trivia)
            {
                cancel.ThrowIfCancellationRequested();
                switch (part.Kind())
                {
                    case SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
                        or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia:
                        comments.Add(part.FullSpan);
                        break;
                    case SyntaxKind.DisabledTextTrivia when part.Span.Length > 0:
                        inactive.Push(part.Span);
                        break;
                }
            }
        }
    }
}
