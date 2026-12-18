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
/// opening bracket's where the language's blocks are brackets (as rainbow braces count it), else how many blocks hold it.</summary>
public readonly record struct CodeBlock(int Opening, int Last, int Column, int Depth);

/// <summary>The blocks of a stretch of lines, the one reader of them: the language's folds where they reach, its own reading
/// (<see cref="BlockReading"/>) between them, from a bounded prefix of each line and of the lines above, so a jump into
/// text never read costs what the stretch costs. Kept and read again in place, so a frame allocates nothing.</summary>
public sealed class CodeBlocks
{
    internal const int PrefixLength = 256;

    private readonly List<CodeBlock> blocks = [];
    private readonly List<int> stack = [];
    private readonly List<int> widths = [];
    private int first;

    /// <summary>The last line read of code or of a string or comment over several lines, where a block closed by a line after
    /// blank lines and line comments ends.</summary>
    private int lastCode;

    public IReadOnlyList<CodeBlock> Blocks => blocks;

    /// <summary>A line's indent in columns, where it is read (int.MaxValue for a blank line, which every guide passes).</summary>
    public int Width(int line) => widths[line - first];

    public void Read(TextSnapshot text, IReadOnlyList<FoldRegion> folds, BlockReading reading, int start, int end, int tab)
    {
        first = start;
        lastCode = -1;
        widths.Clear();
        stack.Clear();
        blocks.Clear();
        if (reading == BlockReading.None)
        {
            return;
        }

        tab = Math.Max(1, tab);
        int from = Math.Max(0, start - 128);
        int visibleStart = text.GetLineStart(start);
        int fromStart = text.GetLineStart(from);
        int fold = Sorted.FirstAtOrAfter(folds, static f => f.Start, fromStart);
        // Include enclosing declarations that started above the local window, each a bracket open where it begins.
        int depth = 0;
        for (int i = Math.Max(0, fold - 128); i < fold; i++)
        {
            FoldRegion region = folds[i];
            if (Structural(region) && region.End <= text.Length && reading != BlockReading.Fenced && region.End > fromStart)
            {
                depth++;
                if (region.End >= visibleStart)
                {
                    int opening = text.GetLineFromOffset(region.Start);
                    Add(opening, text.GetLineFromOffset(region.End), Indent(text, text.GetLine(opening), tab), stack.Count);
                }
            }
        }

        Span<char> buffer = stackalloc char[PrefixLength];
        bool fenced = false;
        string? until = null;
        bool yaml = reading == BlockReading.Yaml;
        bool markup = reading == BlockReading.Elements;
        bool braces = reading == BlockReading.Brackets;
        for (int line = from; line <= end; line++)
        {
            LineSpan span = text.GetLine(line);
            Span<char> part = buffer[..Math.Min(span.Length, buffer.Length)];
            text.CopyTo(span.Start, part);
            ReadOnlySpan<char> code = part.TrimStart(" \t");
            int width = Columns(part[..(part.Length - code.Length)], tab);
            if (line >= start)
            {
                widths.Add(code.IsEmpty && span.Length == part.Length ? int.MaxValue : width);
            }
            while (stack.Count > 0 && blocks[stack[^1]].Last < line)
            {
                stack.RemoveAt(stack.Count - 1);
            }
            if (code.IsEmpty)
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
            if (until is not null)
            {
                if (code.Contains(until, StringComparison.OrdinalIgnoreCase))
                {
                    until = null;
                }
                lastCode = line;
                continue;
            }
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
            while (fold < folds.Count && folds[fold].Start < span.Start)
            {
                fold++;
            }
            int last = -1;
            for (; fold < folds.Count && folds[fold].Start <= span.End; fold++)
            {
                FoldRegion region = folds[fold];
                if (Structural(region) && region.End <= text.Length && region.End > span.End)
                {
                    last = Math.Max(last, text.GetLineFromOffset(region.End));
                }
            }
            code = code.TrimEnd();
            bool opens = reading == BlockReading.Gherkin ? code.StartsWith("Feature:") || code.StartsWith("Rule:") ||
                code.StartsWith("Scenario:") || code.StartsWith("Scenario Outline:") || code.StartsWith("Examples:")
                : (braces || markup) ? code[^1] is '{' or '[' || (markup && code[0] == '<' && !code.StartsWith("</") && !code.EndsWith("/>"))
                : reading == BlockReading.Colons ? code[^1] == ':'
                : !code.EndsWith(",") && !code.EndsWith("(") && !code.StartsWith(".");
            if ((opens || last > line) && (stack.Count == 0 || blocks[stack[^1]].Column < width))
            {
                // A bracket ending the line is the block's, else the one opening the next line (or none) at the depth after it.
                int level = !braces ? stack.Count : Math.Max(0, depth + Balance(code[^1] is '{' or '[' ? code[..^1] : code));
                Add(line, last > line ? last : int.MaxValue, width, level);
            }
            if (braces)
            {
                depth = Math.Max(0, depth + Balance(code));
            }
        }
        Close(end + 1, lastCode);
    }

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

    private static int Indent(TextSnapshot text, LineSpan line, int tab)
    {
        Span<char> prefix = stackalloc char[Math.Min(PrefixLength, line.Length)];
        text.CopyTo(line.Start, prefix);
        return Columns(prefix[..(prefix.Length - prefix.TrimStart(" \t").Length)], tab);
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

    private void Add(int opening, int last, int column, int depth)
    {
        stack.Add(blocks.Count);
        blocks.Add(new(opening, last, column, depth));
    }

    /// <summary>How many brackets a line of code opens less those it closes, outside its strings and its line comment.</summary>
    private static int Balance(ReadOnlySpan<char> code)
    {
        int balance = 0;
        char quote = '\0';
        for (int i = 0; i < code.Length; i++)
        {
            char c = code[i];
            if (quote != '\0')
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'' or '`')
            {
                quote = c;
            }
            else if (c == '/' && i + 1 < code.Length && code[i + 1] == '/')
            {
                break;
            }
            else
            {
                balance += c is '(' or '[' or '{' ? 1 : c is ')' or ']' or '}' ? -1 : 0;
            }
        }
        return balance;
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
