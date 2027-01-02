using System.Text;
using Microsoft.CodeAnalysis;
using Passenger.Text;

namespace Passenger.Languages.WinForms;

/// <summary>A statement's later lines set in and out with its first. What a text holds over several lines is left as it is, as where its lines begin and
/// how they break is its value.</summary>
internal static class LinesOfCode
{
    /// <summary>Code as a file writes it: its later lines indented as its first one is, each broken as the file breaks them.</summary>
    public static string Indented(string code, string indent, string eol, DesignerLanguage language) =>
        code.Contains('\n') ? Relined(code, language.Texts(code), eol, adds: indent, drops: string.Empty) : code;

    /// <summary>An expression's code as it stands in a file, its later lines at its statement's column and broken with '\n'.</summary>
    public static string Of(SyntaxNode expression, SyntaxNode? statement)
    {
        string code = expression.ToString();
        return code.Contains('\n') ? Relined(code, Across(expression, expression.SpanStart), "\n", adds: string.Empty,
            drops: TextNavigation.IndentOf(expression.SyntaxTree.ToString(), (statement ?? expression).SpanStart)) : code;
    }

    /// <summary>Where code's parts stand that go over several lines and are its values, counted from a place.</summary>
    public static IReadOnlyList<(int Start, int End)> Across(SyntaxNode code, int from) =>
        [.. code.DescendantTokens().Where(token => token.Span.Length > 0 && token.Text.Contains('\n')).Select(token => (token.SpanStart - from, token.Span.End - from))];

    private static string Relined(string code, IReadOnlyList<(int Start, int End)> texts, string eol, string adds, string drops)
    {
        StringBuilder lines = new(code.Length);
        int from = 0;
        for (int at = code.IndexOf('\n'); at >= 0; at = code.IndexOf('\n', at + 1))
        {
            if (texts.Any(text => at > text.Start && at < text.End))
            {
                continue;
            }
            lines.Append(code, from, (at > from && code[at - 1] == '\r' ? at - 1 : at) - from).Append(eol);
            from = at + 1;
            from += drops.Length > 0 && code.AsSpan(from).StartsWith(drops) ? drops.Length : 0;
            lines.Append(from < code.Length && code[from] is not ('\r' or '\n') ? adds : string.Empty);
        }
        return lines.Append(code, from, code.Length - from).ToString();
    }
}
