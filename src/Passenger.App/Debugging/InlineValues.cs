using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.App.Debugging;

/// <summary>Inline values: after each line of the stopped method, from its first line to the one it stopped on, the value of
/// each local and parameter that line names, read from the frame's variables. A name that is a member of something else
/// (the <c>count</c> of <c>list.count</c>) is not the local's, nor is one outside the method, a lambda's or a local
/// function's own body where it stopped in one (<see cref="MethodBounds"/>).</summary>
public static class InlineValues
{
    /// <summary>The longest value shown in full; a longer one is cut.</summary>
    private const int Longest = 60;

    /// <summary>The values to show from the file's syntax at a stop's place (the editor's line and column, from zero), by
    /// the editor's lines, those a step changed (<paramref name="changed"/>, by name) marked so.</summary>
    public static IReadOnlyList<LineAnnotation> For(ParsedText syntax, TextPosition stop, IReadOnlyDictionary<string, string> values, IReadOnlySet<string>? changed = null)
    {
        TextSnapshot text = syntax.Text;
        if (values.Count == 0 || stop.Line < 0 || stop.Line >= text.LineCount)
        {
            return [];
        }
        SyntaxNode root = syntax.Root;
        LineSpan line = text.GetLine(stop.Line);
        TextSpan span = MethodBounds.At(syntax, stop.Line, stop.Column) is { } method
            ? TextSpan.FromBounds(method.Start, Math.Max(method.Start, Math.Min(line.End, method.End)))
            : TextSpan.FromBounds(line.Start, line.End);
        Dictionary<int, List<string>> named = [];
        foreach (SyntaxToken token in root.DescendantTokens(span))
        {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || token.SpanStart < span.Start || !values.ContainsKey(token.ValueText) || !NamesVariable(token))
            {
                continue;
            }
            int onLine = text.GetLineFromOffset(token.SpanStart);
            List<string> names = named.TryGetValue(onLine, out List<string>? list) ? list : named[onLine] = [];
            if (!names.Contains(token.ValueText))
            {
                names.Add(token.ValueText);
            }
        }
        return [.. named.OrderBy(p => p.Key).SelectMany(p => p.Value.Select(name =>
            new LineAnnotation(p.Key, $"{name}: {Cut(values[name])}", changed?.Contains(name) == true ? LineAnnotationLook.Changed : LineAnnotationLook.Muted)))];
    }

    /// <summary>A token that names a local or parameter: declaring one, or used alone (not as a member of
    /// something, not a method called by that name).</summary>
    private static bool NamesVariable(SyntaxToken token) => token.Parent switch
    {
        VariableDeclaratorSyntax or ForEachStatementSyntax or ParameterSyntax or SingleVariableDesignationSyntax or CatchDeclarationSyntax => true,
        IdentifierNameSyntax name => name.Parent switch
        {
            MemberAccessExpressionSyntax access => access.Expression == name,
            MemberBindingExpressionSyntax => false,
            InvocationExpressionSyntax invocation => invocation.Expression != name,
            NameColonSyntax or NameEqualsSyntax => false,
            QualifiedNameSyntax => false,
            _ => true,
        },
        _ => false,
    };

    /// <summary>A value as it is shown after a line, cut past <see cref="Longest"/>.</summary>
    public static string Cut(string value) => TextCuts.To(value, Longest);
}
