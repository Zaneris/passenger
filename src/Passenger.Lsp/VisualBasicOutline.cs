using System.Text.RegularExpressions;

namespace Passenger.Lsp;

/// <summary>A Visual Basic file's outline as Roslyn gives it, its methods, properties and the like each spanning its first
/// statement alone, made to span each to its End Sub, End Property or the like, as a C# file's span their bodies: the
/// member a line of code is in is found by it.</summary>
internal static partial class VisualBasicOutline
{
    /// <summary>The outline with each member whole, by the text it is of.</summary>
    public static IReadOnlyList<DocumentSymbol> Whole(IReadOnlyList<DocumentSymbol> outline, ServerLines lines) => Whole(outline, lines, lines.LineCount);

    /// <param name="until">The line (from zero) the holder of these symbols ends on, which none of them reaches.</param>
    private static DocumentSymbol[] Whole(IReadOnlyList<DocumentSymbol> symbols, ServerLines lines, int until)
    {
        DocumentSymbol[] whole = [.. symbols];
        for (int i = 0; i < whole.Length; i++)
        {
            DocumentSymbol symbol = whole[i];
            if (symbol.Children is { Count: > 0 } children)
            {
                whole[i] = symbol with { Children = Whole(children, lines, symbol.Range.End.Line) };
                continue;
            }
            if (symbol.Kind is not (SymbolKind.Method or SymbolKind.Constructor or SymbolKind.Property or SymbolKind.Event or SymbolKind.Operator or SymbolKind.Function))
            {
                continue;
            }
            int next = whole.Select(other => other.Range.Start.Line).Where(line => line > symbol.Range.Start.Line).Append(until).Min();
            // The last end before the next member: a lambda of several lines inside it ends by an End Sub of its own.
            for (int line = next - 1; line > symbol.Range.End.Line; line--)
            {
                int start = lines.OffsetOf(line, 0);
                int end = line + 1 < lines.LineCount ? lines.OffsetOf(line + 1, 0) : lines.Text.Length;
                string code = lines.Text.GetText(new Text.TextRange(start, end - start)).TrimEnd();
                if (Ends().IsMatch(code))
                {
                    whole[i] = symbol with { Range = new LspRange(symbol.Range.Start, new LspPosition(line, code.Length)) };
                    break;
                }
            }
        }
        return whole;
    }

    /// <summary>A line that ends a member, in Visual Basic's any letter case.</summary>
    [GeneratedRegex(@"^\s*End\s+(Sub|Function|Property|Operator|Event)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Ends();
}
