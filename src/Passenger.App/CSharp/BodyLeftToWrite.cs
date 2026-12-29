using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What an action writes into a C# file, followed from before it is made, for the first body it leaves to be
/// written: its <c>throw new NotImplementedException()</c>, a statement with its semicolon or an expression alone, or the
/// <c>else</c> of a question for Windows, for another way elsewhere; never one the file had before.</summary>
internal sealed class BodyLeftToWrite : IDisposable
{
    private readonly TextDocument document;
    private List<TextRange> written = [];

    public BodyLeftToWrite(TextDocument document)
    {
        this.document = document;
        document.Changed += OnChanged;
    }

    /// <summary>Where that throw stands in the document's text now, or what is done elsewhere begins, read from its tree; null with none written.</summary>
    public TextRange? In(SyntaxNode root)
    {
        foreach (TextRange range in written.OrderBy(r => r.Start))
        {
            TextSpan within = new(range.Start, range.Length);
            foreach (SyntaxNode node in root.DescendantNodes(within))
            {
                if (node is IfStatementSyntax { Condition: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(OperatingSystem.IsWindows) } }, Else.Statement: BlockSyntax elsewhere }
                    && within.Contains(elsewhere.Span))
                {
                    return new TextRange(elsewhere.Statements is [{ } first, ..] ? first.SpanStart : elsewhere.OpenBraceToken.Span.End, 0);
                }
                ExpressionSyntax? thrown = node switch
                {
                    ThrowStatementSyntax statement => statement.Expression,
                    ThrowExpressionSyntax expression => expression.Expression,
                    _ => null,
                };
                if (thrown is ObjectCreationExpressionSyntax { Type: NameSyntax type } && Last(type) == nameof(NotImplementedException) && within.Contains(node.Span))
                {
                    return new TextRange(node.SpanStart, node.Span.Length);
                }
            }
        }
        return null;
    }

    public void Dispose() => document.Changed -= OnChanged;

    private static string Last(NameSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => string.Empty,
    };

    private void OnChanged(object? sender, DocumentChangedEventArgs e)
    {
        List<TextRange> now = [.. written.Select(range => TextEditing.MapRange(range, e.Edits))];
        int shift = 0;
        foreach (TextEdit edit in e.Edits)
        {
            now.Add(new TextRange(edit.Start + shift, edit.Text.Length));
            shift += edit.Text.Length - edit.Length;
        }
        written = now;
    }
}
