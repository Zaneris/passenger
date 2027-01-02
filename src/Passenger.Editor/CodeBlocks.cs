using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Whether the editor draws indentation guides, and how.</summary>
public enum GuideStyle
{
    Off,
    Plain,

    /// <summary>Each level's guide in its brackets' colour (<see cref="BraceLevels"/>).</summary>
    Levels,
}

/// <summary>How a language's blocks are read: what opens one where its folds say nothing.</summary>
public enum BlockReading
{
    /// <summary>Prose, data and flat lists: no block.</summary>
    None,

    /// <summary>A line followed by lines indented deeper, but a line that runs on (ending in a comma or a bracket).</summary>
    Indentation,

    /// <summary>A line ending in an opening bracket; a directive or a label at the line's start breaks no block.</summary>
    Brackets,

    /// <summary>An element's start tag, its attributes on lines of their own down to its end.</summary>
    Elements,

    /// <summary>A line ending in a colon (Python, GDScript).</summary>
    Colons,

    /// <summary>Indentation, a list at its parent's own indent counting as inside it.</summary>
    Yaml,

    /// <summary>Gherkin's feature, rule, scenario and examples.</summary>
    Gherkin,

    /// <summary>Markdown: indentation inside a fenced code block alone.</summary>
    Fenced,
}

/// <summary>A block and its opening line, shared by views of the document. Columns count expanded tabs; the depth is its
/// opening bracket's where the highlighter colours brackets by depth (as rainbow braces count it), else how many blocks hold it.
/// <paramref name="Body"/> where the language's folds say it is a member's body.</summary>
public readonly record struct CodeBlock(int Opening, int Last, int Column, int Depth, bool Body = false);

/// <summary>The blocks of a stretch of lines, the one reader of them: the language's folds, each a block however far above
/// it begins and whatever the lines before it read as, and its own reading (<see cref="BlockReading"/>) between them, from
/// a bounded prefix of each line and of the lines above, so a jump into text never read costs what the stretch costs.
/// Kept and read again in place, so a frame allocates nothing.</summary>
public sealed class CodeBlocks
{
    internal const int PrefixLength = 256;

    private readonly List<CodeBlock> blocks = [];
    private readonly List<int> stack = [];
    private readonly List<int> widths = [];
    private readonly List<int> holding = [];

    /// <summary>The line each block's heading begins on, by the block's place, and whether a member's declaration begins there;
    /// <see cref="Unsought"/> until asked for.</summary>
    private readonly List<(int Line, bool Member)> headings = [];
    private const int Unsought = -2;
    private int first;

    /// <summary>The blocks read by indentation that begin above the first line read and hold it, outermost first, and what
    /// they were found for: found again only as that line, the reading or the text above it changes (<see cref="Edited"/>).</summary>
    private readonly List<(int Opening, int Column)> above = [];
    private (int From, int Start, BlockReading Reading, int Tab, TextSnapshot? Text) aboveFor = (-1, 0, BlockReading.None, 0, null);

    /// <summary>The last line read of code or of a string or comment over several lines, where a block closed by a line after
    /// blank lines and line comments ends.</summary>
    private int lastCode;

    public IReadOnlyList<CodeBlock> Blocks => blocks;

    /// <summary>The lines the headings of the blocks holding a line begin on, outermost first: the member's (the outermost
    /// <paramref name="members"/> tells, or the folds where it can't), then as many of the innermost as <paramref name="into"/>
    /// has room for. Blocks with one heading between them count once, one with none not at all.</summary>
    public int Headings(TextSnapshot text, int line, int tab, Span<int> into, IMemberTeller? members = null)
    {
        int count = 0;
        int inner = -1;
        int member = -1;
        bool kept = false;
        for (int i = blocks.Count - 1; i >= 0 && into.Length > 0; i--)
        {
            CodeBlock block = blocks[i];
            if (block.Opening >= line || line > block.Last || HeadingOf(text, i, tab, members) is not { Line: >= 0 } heading)
            {
                continue;
            }
            if (heading.Line != inner && count < into.Length)
            {
                into[count++] = heading.Line;
            }
            inner = heading.Line;
            if (heading.Member)
            {
                (member, kept) = (heading.Line, into[count - 1] == heading.Line);
            }
        }
        if (member >= 0 && !kept)
        {
            // Further out than every heading there was room for, so in the outermost one's place.
            into[count - 1] = member;
        }
        into[..count].Reverse();
        return count;
    }

    /// <summary>The most lines a heading is looked for above its block's opening.</summary>
    private const int MostHeading = 64;

    /// <summary>The line a block's heading begins on, looked for once a reading: its opening line, or above one that only
    /// goes on or closes what a line before began (a signature over several lines, a brace of its own) the nearest indented
    /// no deeper than the block that does not; -1 for a block with none (a bare pair of brackets).</summary>
    private (int Line, bool Member) HeadingOf(TextSnapshot text, int index, int tab, IMemberTeller? members)
    {
        while (headings.Count < blocks.Count)
        {
            headings.Add((Unsought, false));
        }
        if (headings[index].Line == Unsought)
        {
            int line = FindHeading(text, blocks[index], tab);
            headings[index] = (line, line >= 0 && (members?.BeginsMember(text, line) ?? blocks[index].Body));
        }
        return headings[index];
    }

    private static int FindHeading(TextSnapshot text, CodeBlock block, int tab)
    {
        Span<char> buffer = stackalloc char[PrefixLength];
        bool bare = false;
        for (int line = block.Opening; line >= Math.Max(0, block.Opening - MostHeading); line--)
        {
            LineSpan span = text.GetLine(line);
            ReadOnlySpan<char> code = CodeOf(text, span, tab, buffer, out int width);
            code = code.TrimEnd();
            if (code.IsEmpty)
            {
                continue;
            }
            if (bare && code[^1] is ';' or ',' or '{' or '}' or '[' or ']')
            {
                return -1;
            }
            bare = code is "{" or "[";
            if (!bare && width <= block.Column && !GoesOn(code))
            {
                return line;
            }
        }
        return -1;
    }

    /// <summary>Whether a line begins by closing what a line above opened, with nothing of its own after it: a signature's
    /// or a call's last line, where <c>} else {</c> is a heading itself.</summary>
    private static bool GoesOn(ReadOnlySpan<char> code)
    {
        if (code[0] is ')' or ']' or '>' || code.StartsWith("/>"))
        {
            return true;
        }
        ReadOnlySpan<char> after = code[0] == '}' ? code[1..].TrimStart() : code;
        return code[0] == '}' && (after.IsEmpty || !char.IsLetter(after[0]));
    }

    /// <summary>A line's indent in columns, where it is read (int.MaxValue for a blank line, which every guide passes).</summary>
    public int Width(int line) => widths[line - first];

    /// <summary>The text changed from an offset on: the blocks found above the lines read stand where it changed below
    /// them, for the text as it stands next, and are found again where it reached them.</summary>
    public void Edited(int offset) => aboveFor = offset < aboveFor.Start ? aboveFor with { From = -1 } : aboveFor with { Text = null };

    /// <summary>Lets go of the text the blocks above were found in.</summary>
    public void Forget() => aboveFor = (-1, 0, BlockReading.None, 0, null);

    /// <summary>Reads the blocks of lines <paramref name="start"/> to <paramref name="end"/>. Where the highlighter
    /// (<paramref name="matcher"/>) knows them, the lines the reading begins on inside a string are no code, and by
    /// <paramref name="levels"/> a block of brackets takes its opening bracket's depth, so its guide is that bracket's
    /// colour; any other block's depth is how many blocks hold it.</summary>
    public void Read(TextSnapshot text, IReadOnlyList<FoldRegion> folds, BlockReading reading, int start, int end, int tab, IBraceMatcher? matcher = null, bool levels = true)
    {
        IBraceMatcher? depths = levels ? matcher : null;
        first = start;
        lastCode = -1;
        widths.Clear();
        stack.Clear();
        blocks.Clear();
        headings.Clear();
        if (reading == BlockReading.None)
        {
            return;
        }

        tab = Math.Max(1, tab);
        int from = Math.Max(0, start - 128);
        int visibleStart = text.GetLineStart(start);
        int fromStart = text.GetLineStart(from);
        int fold = Sorted.FirstAtOrAfter(folds, static f => f.Start, fromStart);
        bool yaml = reading == BlockReading.Yaml;
        bool markup = reading == BlockReading.Elements;
        bool braces = reading == BlockReading.Brackets;
        // The folds begun above that reach the lines asked for, however far above they begin.
        holding.Clear();
        Holding(folds, fold, visibleStart, holding);
        foreach (int held in holding)
        {
            FoldRegion region = folds[held];
            if (Structural(region) && region.End <= text.Length && reading != BlockReading.Fenced)
            {
                int opening = text.GetLineFromOffset(region.Start);
                int closing = text.GetLineFromOffset(region.End);
                Add(opening, closing, Math.Min(Indent(text, text.GetLine(opening), tab), Shallowest(text, closing, tab)),
                    (braces ? Level(text, depths, opening, EndsOpen(text, opening)) : null) ?? stack.Count, region.Kind == FoldKind.Body);
            }
        }

        if (from > 0 && reading is BlockReading.Indentation or BlockReading.Colons or BlockReading.Yaml)
        {
            // Read by indentation, a language has no folds to tell the blocks begun far above: they are looked for once.
            if (aboveFor.From != from || aboveFor.Reading != reading || aboveFor.Tab != tab || (aboveFor.Text is not null && !ReferenceEquals(aboveFor.Text, text)))
            {
                FindAbove(text, reading, from, tab, matcher);
            }
            aboveFor = (from, fromStart, reading, tab, text);
            foreach ((int opening, int column) in above)
            {
                Add(opening, int.MaxValue, column, stack.Count);
            }
        }

        Span<char> buffer = stackalloc char[PrefixLength];
        bool fenced = false;
        string? until = null;
        // A reading begun inside a string over many lines passes the string's lines, as the highlighter tells them.
        bool inString = from > 0 && matcher?.BeginsInString(text, from) == true;
        if (reading == BlockReading.Fenced)
        {
            // Markdown's string over lines is a fence's code, which is what is read.
            (fenced, inString) = (inString, false);
        }
        for (int line = from; line <= end; line++)
        {
            LineSpan span = text.GetLine(line);
            ReadOnlySpan<char> code = CodeOf(text, span, tab, buffer, out int width);
            if (line >= start)
            {
                widths.Add(code.IsEmpty && span.Length <= buffer.Length ? int.MaxValue : width);
            }
            while (stack.Count > 0 && blocks[stack[^1]].Last < line)
            {
                stack.RemoveAt(stack.Count - 1);
            }
            if (inString)
            {
                inString = line < end && matcher!.BeginsInString(text, line + 1) == true;
                lastCode = line;
                continue;
            }
            if (NoCode(code))
            {
                continue;
            }
            if (reading == BlockReading.Fenced)
            {
                if (code.StartsWith("```") || code.StartsWith("~~~"))
                {
                    fenced = !fenced;
                    Close(line, lastCode);
                    continue;
                }
                if (!fenced)
                {
                    continue;
                }
            }
            while (fold < folds.Count && folds[fold].Start < span.Start)
            {
                fold++;
            }
            int last = -1;
            bool body = false;
            for (; fold < folds.Count && folds[fold].Start <= span.End; fold++)
            {
                FoldRegion region = folds[fold];
                if (Structural(region) && region.End <= text.Length && region.End > span.End)
                {
                    last = Math.Max(last, text.GetLineFromOffset(region.End));
                    body |= region.Kind == FoldKind.Body;
                }
            }
            if (last > line)
            {
                // A fold begins in code: whatever was read as a string or a comment running on to here has ended.
                until = null;
            }
            else if (until is not null)
            {
                if (code.Contains(until, StringComparison.OrdinalIgnoreCase))
                {
                    until = null;
                }
                lastCode = line;
                continue;
            }
            else
            {
                string? stop = code.StartsWith("/*") ? "*/" : code.StartsWith("<!--") ? "-->"
                    : markup && code.StartsWith("<pre", StringComparison.OrdinalIgnoreCase) ? "</pre>"
                    : code.Contains("\"\"\"", StringComparison.Ordinal) ? "\"\"\"" : null;
                if (stop is not null)
                {
                    if (code[(stop == "\"\"\"" ? code.IndexOf(stop, StringComparison.Ordinal) + 3 : 0)..].IndexOf(stop, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        until = stop;
                    }
                    lastCode = line;
                    continue;
                }
                // A comment, a directive or a label stands where it likes, breaking no block (a selector opening one does).
                if (code.StartsWith("//") || code[0] == '#' && (reading is BlockReading.Colons or BlockReading.Yaml or BlockReading.Indentation
                    || braces && !code.TrimEnd().EndsWith("{")) || braces && code.TrimEnd().EndsWith(":"))
                {
                    continue;
                }
            }
            int before = lastCode;
            lastCode = line;

            while (stack.Count > 0)
            {
                CodeBlock top = blocks[stack[^1]];
                if (top.Last != int.MaxValue || top.Column < width || (yaml && top.Column == width && code.StartsWith("- ") && !ListItem(text, top)))
                {
                    break;
                }
                CloseOne(line, before);
            }
            code = code.TrimEnd();
            bool opens = reading == BlockReading.Gherkin ? code.StartsWith("Feature:") || code.StartsWith("Rule:") ||
                code.StartsWith("Scenario:") || code.StartsWith("Scenario Outline:") || code.StartsWith("Examples:")
                : (braces || markup) ? code[^1] is '{' or '[' || (markup && code[0] == '<' && !code.StartsWith("</") && !code.EndsWith("/>"))
                : reading == BlockReading.Colons ? code[^1] == ':'
                : !code.EndsWith(",") && !code.EndsWith("(") && !code.StartsWith(".");
            // A fold begun on the last line of a heading that runs over lines stands where its last line does.
            int column = last > line ? Math.Min(width, Shallowest(text, last, tab)) : width;
            if (last > line)
            {
                // The language's own fold: a block ending on its line is beside it, one read by indentation it stands left of ends.
                while (stack.Count > 0 && blocks[stack[^1]].Last <= line)
                {
                    stack.RemoveAt(stack.Count - 1);
                }
                while (stack.Count > 0 && blocks[stack[^1]] is { Last: int.MaxValue } open && open.Column >= column)
                {
                    CloseOne(line + 1, line);
                }
            }
            if (last > line || (opens && (stack.Count == 0 || blocks[stack[^1]].Column < width)))
            {
                // A fold ending above the lines asked for draws no guide there: its depth is asked of nobody.
                bool reaches = last < line || last >= start;
                Add(line, last > line ? last : int.MaxValue, column, (braces && reaches ? Level(text, depths, line, code[^1] is '{' or '[') : null) ?? stack.Count, body);
            }
        }
        Close(end + 1, lastCode);
    }

    /// <summary>The most lines read above the first for the blocks that hold it.</summary>
    private const int MostAbove = 4096;

    /// <summary>Finds the blocks read by indentation that hold a line and begin above it: going up, each line indented less
    /// than every line passed that opens a block, and a YAML list's parent at the list's own indent; a string's lines, as
    /// the highlighter tells them, comments and lines of three quotes are passed.</summary>
    private void FindAbove(TextSnapshot text, BlockReading reading, int from, int tab, IBraceMatcher? matcher)
    {
        above.Clear();
        Span<char> buffer = stackalloc char[PrefixLength];
        int limit = int.MaxValue;
        bool item = false;
        for (int line = from - 1; line >= Math.Max(0, from - MostAbove) && limit > 0; line--)
        {
            LineSpan span = text.GetLine(line);
            ReadOnlySpan<char> code = CodeOf(text, span, tab, buffer, out int width);
            if (NoCode(code) || code[0] == '#' || code.StartsWith("//") || code.Contains("\"\"\"", StringComparison.Ordinal) || matcher?.BeginsInString(text, line) == true)
            {
                continue;
            }
            bool listed = code.StartsWith("- ");
            bool parent = reading == BlockReading.Yaml && width == limit && item && !listed;
            if (width < limit || parent)
            {
                code = code.TrimEnd();
                if (reading == BlockReading.Colons ? code[^1] == ':' : !code.EndsWith(",") && !code.EndsWith("(") && !code.StartsWith("."))
                {
                    above.Insert(0, (line, width));
                }
                limit = width;
                item = listed;
            }
        }
    }

    /// <summary>Whether a line's text after its indent holds no code: none, or white space alone (a break only Roslyn counts,
    /// a lone carriage return, U+0085, U+2028 or U+2029, or a form feed among it), which opens and closes no block and is
    /// no block's last line. What it holds is still drawn where it stands, so its width is its indent all the same.</summary>
    private static bool NoCode(ReadOnlySpan<char> code) => code.IsWhiteSpace();

    /// <summary>Whether a YAML block opens with a list's item, whose next item at its indent is beside it, not inside.</summary>
    private static bool ListItem(TextSnapshot text, CodeBlock block)
    {
        LineSpan opening = text.GetLine(block.Opening);
        if (opening.Length < block.Column + 2)
        {
            return false;
        }
        Span<char> two = stackalloc char[2];
        text.CopyTo(opening.Start + block.Column, two);
        return two is "- ";
    }

    private static bool Structural(FoldRegion region) => region is { Folded: false, Kind: FoldKind.Body or FoldKind.Code or FoldKind.Tag };

    /// <summary>The folds before <paramref name="before"/> that reach an offset, by their place, outermost first.</summary>
    private static void Holding(IReadOnlyList<FoldRegion> folds, int before, int offset, List<int> into)
    {
        if (folds is FoldList list)
        {
            list.Reaching(before, offset, into);
            return;
        }
        for (int i = 0; i < before; i++)
        {
            if (folds[i].End >= offset)
            {
                into.Add(i);
            }
        }
    }

    /// <summary>The depth of the bracket that opens a block begun on a line, as <paramref name="depths"/> counts it: the
    /// bracket ending the line (<paramref name="ends"/>) or alone on the next is open after it, any other at its end.</summary>
    private static int? Level(TextSnapshot text, IBraceMatcher? depths, int opening, bool ends) =>
        depths?.DepthAt(text, text.GetLine(opening).End) is int after ? Math.Max(0, !ends && OpensWith(text, opening + 1) ? after : after - 1) : null;

    /// <summary>Whether a line's code begins with an opening bracket.</summary>
    private static bool OpensWith(TextSnapshot text, int line)
    {
        if (line >= text.LineCount)
        {
            return false;
        }
        LineSpan span = text.GetLine(line);
        for (int i = span.Start; i < span.End; i++)
        {
            if (text[i] is not (' ' or '\t'))
            {
                return text[i] is '{' or '[';
            }
        }
        return false;
    }

    /// <summary>Whether a line's last character but its white space is an opening bracket.</summary>
    private static bool EndsOpen(TextSnapshot text, int line)
    {
        LineSpan span = text.GetLine(line);
        for (int i = span.End - 1; i >= span.Start; i--)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                return text[i] is '{' or '[';
            }
        }
        return false;
    }

    /// <summary>A line's text after its indent, as far as the buffer holds the line, and the indent's width in columns.</summary>
    private static ReadOnlySpan<char> CodeOf(TextSnapshot text, LineSpan line, int tab, Span<char> buffer, out int width)
    {
        Span<char> prefix = buffer[..Math.Min(line.Length, buffer.Length)];
        text.CopyTo(line.Start, prefix);
        ReadOnlySpan<char> code = prefix.TrimStart(" \t");
        width = Columns(prefix[..(prefix.Length - code.Length)], tab);
        return code;
    }

    private static int Indent(TextSnapshot text, LineSpan line, int tab)
    {
        CodeOf(text, line, tab, stackalloc char[Math.Min(PrefixLength, line.Length)], out int width);
        return width;
    }

    /// <summary>A line's indent in columns, int.MaxValue where it holds no code.</summary>
    private static int Shallowest(TextSnapshot text, int line, int tab)
    {
        LineSpan span = text.GetLine(line);
        Span<char> prefix = stackalloc char[Math.Min(PrefixLength, span.Length)];
        text.CopyTo(span.Start, prefix);
        int blank = prefix.Length - prefix.TrimStart(" \t").Length;
        return blank == span.Length ? int.MaxValue : Columns(prefix[..blank], tab);
    }

    private static int Columns(ReadOnlySpan<char> prefix, int tab)
    {
        int column = 0;
        foreach (char c in prefix)
        {
            column += c == '\t' ? tab - column % tab : 1;
        }
        return column;
    }

    private void Add(int opening, int last, int column, int depth, bool body = false)
    {
        stack.Add(blocks.Count);
        blocks.Add(new(opening, last, column, depth, body));
    }

    private void Close(int line, int before)
    {
        while (stack.Count > 0)
        {
            CloseOne(line, before);
        }
    }

    /// <summary>The innermost block closed by <paramref name="line"/>, ending at its last line of code
    /// (<paramref name="before"/>), the blank lines and line comments after it outside; one holding none is no block.</summary>
    private void CloseOne(int line, int before)
    {
        int index = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        CodeBlock block = blocks[index];
        if (block.Last == int.MaxValue)
        {
            int last = Math.Min(line - 1, before);
            if (last <= block.Opening && index == blocks.Count - 1)
            {
                blocks.RemoveAt(index);
            }
            else
            {
                blocks[index] = block with { Last = last };
            }
        }
    }
}
