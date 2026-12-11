using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>A language server's folding ranges laid as the editor's own regions are, whichever server gave them (Razor's
/// C#, its markup's elements and its own blocks, the HTML server's elements and embedded code, CSS's, SCSS's and Less's
/// rules, TypeScript's blocks and literals; <see cref="ServerFolds"/>): each from the end of its first line, a block's closer
/// in its placeholder, whether the server ends it at a place past its closer (Roslyn's) or with a whole line, the line
/// before the closer's (CSS's rules, TypeScript's blocks) or the closer's own (TypeScript's arrays, the HTML server's
/// script); an element taking in its end tag.</summary>
public static class ServerFoldRanges
{
    /// <summary>A server's ranges as regions of the text they answer, in order, each laid as its kind and end say, one
    /// holding no line after its first once laid passed over, as is a comment range on a run of line comments
    /// (<paramref name="lineComment"/>'s), which folds as the grammar reads it (<see cref="CommentRun"/>). Reads nothing but
    /// what it is given, so it runs off the window's thread.</summary>
    public static FoldList Laid(TextSnapshot text, IReadOnlyList<LspFoldingRange> ranges, string? lineComment = null)
    {
        ServerLines lines = ServerLines.Of(text);
        List<FoldRegion> found = new(ranges.Count);
        foreach (LspFoldingRange range in ranges)
        {
            if (range.StartLine >= 0 && range.EndLine > range.StartLine && range.EndLine < lines.LineCount && Laid(text, lines, range, lineComment) is { } region)
            {
                found.Add(region);
            }
        }
        found.Sort(static (a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.End.CompareTo(a.End));
        List<FoldRegion> distinct = new(found.Count);
        foreach (FoldRegion region in found)
        {
            // Two ranges laid alike fold as one.
            if (distinct.Count == 0 || distinct[^1].Start != region.Start || distinct[^1].End != region.End)
            {
                distinct.Add(region);
            }
        }
        return FoldList.Of(distinct);
    }

    /// <summary>A range laid: a region or the imports to the end of its last line; a range ended at a place by its closer
    /// (<see cref="Closed"/>); one ended with a whole line by the closer of the bracket its first line ends with
    /// (<see cref="CloserEnd"/>), else at the end tag or the end of a start tag the next line holds, as XML's elements fold,
    /// else with that line.</summary>
    private static FoldRegion? Laid(TextSnapshot text, ServerLines lines, LspFoldingRange range, string? lineComment)
    {
        int first = text.GetLineFromOffset(lines.OffsetOf(range.StartLine, 0));
        int start = text.GetLine(first).End;
        FoldKind kind = range.Kind switch
        {
            FoldingRangeKinds.Comment => FoldKind.Comment,
            FoldingRangeKinds.Imports => FoldKind.Imports,
            FoldingRangeKinds.Region => FoldKind.Region,
            FoldingRangeKinds.Implementation => FoldKind.Body,
            _ => FoldKind.Code,
        };
        if (kind == FoldKind.Comment && lineComment is not null && CommentRun.AloneAt(text, first, Indentation(text.GetLineText(first)).Length, lineComment))
        {
            return null;
        }
        int end = lines.OffsetOf(range.EndLine, range.EndCharacter ?? int.MaxValue);
        int last = text.GetLineFromOffset(end);
        int lineEnd = text.GetLine(last).End;
        if (last <= first)
        {
            return null;
        }
        if (kind is FoldKind.Region or FoldKind.Imports)
        {
            return new FoldRegion(start, lineEnd, FoldPlaceholder.Hidden, Kind: kind);
        }
        if (range.EndCharacter is not null)
        {
            return kind == FoldKind.Comment ? new FoldRegion(start, end, FoldPlaceholder.Hidden, Kind: kind) : Closed(text, first, start, end, kind);
        }
        if (kind == FoldKind.Comment)
        {
            return new FoldRegion(start, lineEnd, CommentEnd(text.GetLineText(last)), Kind: kind);
        }
        if (CloserEnd(text, first, last) is int closed)
        {
            return Closed(text, first, start, closed, kind);
        }
        if (last + 1 < text.LineCount && TagEnd(text, first, last + 1) is (int tagEnd, string placeholder))
        {
            return new FoldRegion(start, tagEnd < 0 ? lineEnd : tagEnd, placeholder, Kind: FoldKind.Tag);
        }
        return new FoldRegion(start, lineEnd, FoldPlaceholder.Hidden, Kind: kind);
    }

    /// <summary>Past the closer of the bracket a range's first line ends with, where its last line or the next begins with it
    /// at the first line's indentation, as a closer lines up with what it closes; null where neither does.</summary>
    private static int? CloserEnd(TextSnapshot text, int first, int last)
    {
        string opening = text.GetLineText(first);
        ReadOnlySpan<char> code = opening.AsSpan().TrimEnd();
        char closer = code.IsEmpty ? '\0' : code[^1] switch
        {
            '{' => '}',
            '[' => ']',
            '(' => ')',
            _ => '\0',
        };
        if (closer == '\0')
        {
            return null;
        }
        ReadOnlySpan<char> indent = Indentation(opening);
        for (int line = last; line <= last + 1 && line < text.LineCount; line++)
        {
            string closing = text.GetLineText(line);
            if (closing.AsSpan().StartsWith(indent, StringComparison.Ordinal) && closing.Length > indent.Length && closing[indent.Length] == closer)
            {
                return text.GetLineStart(line) + indent.Length + 1;
            }
        }
        return null;
    }

    /// <summary>The spaces and tabs a line begins with.</summary>
    private static ReadOnlySpan<char> Indentation(string line) => line.AsSpan(0, line.Length - line.AsSpan().TrimStart(" \t").Length);

    /// <summary>A range ending at <paramref name="end"/>, past its closer (a brace, a bracket, a parenthesis): to there with
    /// the closer in its placeholder, a <c>;</c> or <c>,</c> ending its line folded with it; where other code goes on past it
    /// on its line (<c>} else {</c>, <c>}, 10);</c>), to the end of the line before, that line left showing.</summary>
    private static FoldRegion? Closed(TextSnapshot text, int first, int start, int end, FoldKind kind)
    {
        int last = text.GetLineFromOffset(end);
        LineSpan line = text.GetLine(last);
        int closer = end;
        while (closer > line.Start && char.IsWhiteSpace(text[closer - 1]))
        {
            closer--;
        }
        char closing = closer > line.Start ? text[closer - 1] : '\0';
        string opening = text.GetLineText(first).TrimEnd();
        bool braceAlone = !opening.EndsWith('{');
        if (!IsBlank(text, end, line.End) && !EndsWithPunctuation(text, end, line.End))
        {
            return last - 1 > first
                ? new FoldRegion(start, text.GetLine(last - 1).End, closing == '}' && braceAlone ? FoldPlaceholder.AfterBrace : FoldPlaceholder.Hidden, Kind: kind)
                : null;
        }
        string placeholder = closing switch
        {
            '}' => braceAlone ? FoldPlaceholder.InBraces : FoldPlaceholder.BeforeBrace,
            ']' when opening.EndsWith('[') => FoldPlaceholder.BeforeBracket,
            ')' when opening.EndsWith('(') => FoldPlaceholder.BeforeParenthesis,
            _ => FoldPlaceholder.Hidden,
        };
        return new FoldRegion(start, IsBlank(text, end, line.End) ? end : closer, placeholder, Kind: kind);
    }

    /// <summary>Whether a line's text from <paramref name="from"/> to its end is a <c>;</c> or a <c>,</c> alone, beside
    /// white space.</summary>
    private static bool EndsWithPunctuation(TextSnapshot text, int from, int to)
    {
        int marks = 0;
        for (int i = from; i < to; i++)
        {
            if (text[i] is ';' or ',')
            {
                marks++;
            }
            else if (!char.IsWhiteSpace(text[i]))
            {
                return false;
            }
        }
        return marks == 1;
    }

    /// <summary>Where an element whose content ends on the line before <paramref name="line"/> ends, with the placeholder that
    /// shows its end: past the end tag the line begins with, of an element the first line starts, or past the <c>/&gt;</c>
    /// that ends a start tag over several lines; -1 for an end tag that code goes on past, which stays showing; null for a line
    /// that ends no element.</summary>
    private static (int End, string Placeholder)? TagEnd(TextSnapshot text, int first, int line)
    {
        string code = text.GetLineText(line);
        int at = code.Length - code.AsSpan().TrimStart().Length;
        if (code.AsSpan(at).StartsWith("</", StringComparison.Ordinal) && at + 2 < code.Length && MarkupNames.IsNameStart(code[at + 2]))
        {
            int name = at + 2;
            int past = name + 1;
            while (past < code.Length && MarkupNames.IsNameChar(code[past]))
            {
                past++;
            }
            int close = code.IndexOf('>', past);
            if (close < 0 || !code.AsSpan(past, close - past).IsWhiteSpace() || !Starts(text.GetLineText(first), code.AsSpan(name, past - name)))
            {
                return null;
            }
            return code.AsSpan(close + 1).IsWhiteSpace()
                ? (text.GetLineStart(line) + close + 1, FoldPlaceholder.BeforeEndTag(code.AsSpan(name, past - name)))
                : (-1, FoldPlaceholder.Hidden);
        }
        ReadOnlySpan<char> trimmed = code.AsSpan().TrimEnd();
        return trimmed.EndsWith("/>", StringComparison.Ordinal) && !trimmed.Contains('<')
            ? (text.GetLineStart(line) + trimmed.Length, FoldPlaceholder.BeforeEmptyTagEnd)
            : null;
    }

    /// <summary>Whether a line starts an element of a name, as HTML reads names, whatever their case.</summary>
    private static bool Starts(string line, ReadOnlySpan<char> name)
    {
        for (int at = line.IndexOf('<', StringComparison.Ordinal); at >= 0; at = line.IndexOf('<', at + 1))
        {
            int past = at + 1 + name.Length;
            if (line.AsSpan(at + 1).StartsWith(name, StringComparison.OrdinalIgnoreCase) && (past == line.Length || !MarkupNames.IsNameChar(line[past])))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The placeholder of a comment ending on a line: its closer after the ellipsis where the line ends with one.</summary>
    private static string CommentEnd(string line)
    {
        ReadOnlySpan<char> trimmed = line.AsSpan().TrimEnd();
        return trimmed.EndsWith("-->", StringComparison.Ordinal) ? FoldPlaceholder.BeforeXmlCommentEnd
            : trimmed.EndsWith("*/", StringComparison.Ordinal) ? FoldPlaceholder.BeforeCommentEnd
            : FoldPlaceholder.Hidden;
    }

    private static bool IsBlank(TextSnapshot text, int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                return false;
            }
        }
        return true;
    }
}
