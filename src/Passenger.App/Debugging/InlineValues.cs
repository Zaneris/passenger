using System.Collections.ObjectModel;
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
/// each local and parameter that line names, read from the frame's variables; on the stop's own line, the value a local
/// will take there as the debugger reads it ahead, after an arrow. A name that is a member of something else (the
/// <c>count</c> of <c>list.count</c>) is not the local's, nor is one outside the method, a lambda's or a local function's
/// own body where it stopped in one (<see cref="MethodBounds"/>).</summary>
public static class InlineValues
{
    /// <summary>The longest value shown in full; a longer one is cut.</summary>
    private const int Longest = 60;

    /// <summary>The values to show from the file's syntax at a stop's place (the editor's line and column, from zero), by
    /// the editor's lines, those a step changed (<paramref name="changed"/>, by name) marked so. On the stop's line each
    /// value <paramref name="ahead"/> names follows the local's value now ("total: 10 → 15"), or stands in its place for a
    /// local the line declares from the stop on ("score → 60"), whose value now is none of its own: it has none until its
    /// declaration runs, so without a value ahead it shows nothing.</summary>
    public static IReadOnlyList<LineAnnotation> For(ParsedText syntax, TextPosition stop, IReadOnlyDictionary<string, string> values,
        IReadOnlySet<string>? changed = null, IReadOnlyDictionary<string, string>? ahead = null)
    {
        TextSnapshot text = syntax.Text;
        ahead ??= ReadOnlyDictionary<string, string>.Empty;
        if (values.Count == 0 && ahead.Count == 0 || stop.Line < 0 || stop.Line >= text.LineCount)
        {
            return [];
        }
        SyntaxNode root = syntax.Root;
        LineSpan line = text.GetLine(stop.Line);
        int at = line.Start + Math.Clamp(stop.Column, 0, line.Length);
        TextSpan span = MethodBounds.At(syntax, stop.Line, stop.Column) is { } method
            ? TextSpan.FromBounds(method.Start, Math.Max(method.Start, Math.Min(line.End, method.End)))
            : TextSpan.FromBounds(line.Start, line.End);
        HashSet<string> undeclared = [];
        Dictionary<int, List<string>> named = [];
        foreach (SyntaxToken token in root.DescendantTokens(span))
        {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || token.SpanStart < span.Start)
            {
                continue;
            }
            int onLine = text.GetLineFromOffset(token.SpanStart);
            if (onLine == stop.Line && token.SpanStart >= at && Declares(token))
            {
                undeclared.Add(token.ValueText);
            }
            if (!(values.ContainsKey(token.ValueText) || onLine == stop.Line && ahead.ContainsKey(token.ValueText)) || !NamesVariable(token))
            {
                continue;
            }
            List<string> names = named.TryGetValue(onLine, out List<string>? list) ? list : named[onLine] = [];
            if (!names.Contains(token.ValueText))
            {
                names.Add(token.ValueText);
            }
        }
        List<LineAnnotation> shown = [];
        foreach ((int onLine, List<string> names) in named.OrderBy(p => p.Key))
        {
            foreach (string name in names)
            {
                bool stopped = onLine == stop.Line;
                bool now = values.TryGetValue(name, out string? value) && !(stopped && undeclared.Contains(name));
                LineAnnotationLook look = now && changed?.Contains(name) == true ? LineAnnotationLook.Changed : LineAnnotationLook.Muted;
                if (stopped && ahead.TryGetValue(name, out string? taken))
                {
                    shown.Add(new LineAnnotation(onLine, now ? $"{name}: {Cut(value!)} → {Cut(taken)}" : $"{name} → {Cut(taken)}", look));
                }
                else if (now)
                {
                    shown.Add(new LineAnnotation(onLine, $"{name}: {Cut(value!)}", look));
                }
            }
        }
        return shown;
    }

    /// <summary>A token that declares a local: a variable's, a pattern's, a foreach's or a catch's.</summary>
    private static bool Declares(SyntaxToken token) => token.Parent switch
    {
        VariableDeclaratorSyntax or SingleVariableDesignationSyntax or CatchDeclarationSyntax => true,
        ForEachStatementSyntax loop => loop.Identifier == token,
        _ => false,
    };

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
