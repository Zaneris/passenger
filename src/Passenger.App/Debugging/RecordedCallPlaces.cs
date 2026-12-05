using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Dap;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.App.Debugging;

/// <summary>Where a line's recorded calls are written on it, for Smart Step Into from a recorded moment: the line's
/// invocations and object creations in the order they run (each after what it holds), each recorded call matched in turn to
/// the next one written with its name (a constructor's by its type's), at that name; a call matched to none is left out.</summary>
public static class RecordedCallPlaces
{
    /// <param name="line">The line, from zero, in <paramref name="parsed"/>'s text.</param>
    /// <param name="calls">The calls recorded at the line, in the order they ran, each with where a step into it goes.</param>
    public static List<(TextRange Range, MomentPlace Into)> On(ParsedText parsed, int line, IReadOnlyList<(MomentPlace Into, DapMoment Call)> calls)
    {
        TextSnapshot text = parsed.Text;
        if (line < 0 || line >= text.LineCount)
        {
            return [];
        }
        LineSpan row = text.GetLine(line);
        Microsoft.CodeAnalysis.Text.TextSpan span = new(row.Start, row.Length);
        // Each ends after everything it holds, so by their ends they stand in the order they run.
        List<(string Name, bool Creation, Microsoft.CodeAnalysis.Text.TextSpan At)> written = [.. parsed.Root.DescendantNodes(span)
            .Select(node => (Node: node, Named: Written(node)))
            .Where(call => call.Named is { } named && span.Contains(named.At))
            .OrderBy(call => call.Node.Span.End)
            .Select(call => call.Named!.Value)];
        List<(TextRange, MomentPlace)> placed = [];
        int next = 0;
        foreach ((MomentPlace into, DapMoment call) in calls)
        {
            (string name, bool creation) = Called(call.Said.Format);
            for (int at = next; at < written.Count; at++)
            {
                if (written[at].Creation == creation && written[at].Name == name)
                {
                    placed.Add((new TextRange(written[at].At.Start, written[at].At.Length), into));
                    next = at + 1;
                    break;
                }
            }
        }
        return placed;
    }

    /// <summary>A call written in code: the name it calls and where that name is written, a creation's type and its new.</summary>
    private static (string Name, bool Creation, Microsoft.CodeAnalysis.Text.TextSpan At)? Written(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax { Expression: IdentifierNameSyntax name } => (name.Identifier.ValueText, false, name.Identifier.Span),
        InvocationExpressionSyntax { Expression: GenericNameSyntax name } => (name.Identifier.ValueText, false, name.Identifier.Span),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } => (access.Name.Identifier.ValueText, false, access.Name.Identifier.Span),
        InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax binding } => (binding.Name.Identifier.ValueText, false, binding.Name.Identifier.Span),
        ObjectCreationExpressionSyntax creation when Rightmost(creation.Type) is { } type =>
            (type, true, Microsoft.CodeAnalysis.Text.TextSpan.FromBounds(creation.NewKeyword.SpanStart, creation.Type.Span.End)),
        _ => null,
    };

    private static string? Rightmost(TypeSyntax type) => type switch
    {
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };

    /// <summary>The name a recorded call's words give its method ("Add(2, 3)" Add, "Box&lt;int&gt;.Take()" Take) and whether
    /// it is a constructor ("new Item(…)", by its type's name).</summary>
    private static (string Name, bool Creation) Called(string said)
    {
        bool creation = said.StartsWith("new ", StringComparison.Ordinal);
        System.Text.StringBuilder name = new();
        int depth = 0;
        foreach (char c in creation ? said[4..] : said)
        {
            if (c == '(' && depth == 0)
            {
                break;
            }
            depth += c == '<' ? 1 : c == '>' && depth > 0 ? -1 : 0;
            if (depth == 0 && c != '>')
            {
                name.Append(c);
            }
        }
        string head = name.ToString();
        return (head[(head.LastIndexOf('.') + 1)..], creation);
    }
}
