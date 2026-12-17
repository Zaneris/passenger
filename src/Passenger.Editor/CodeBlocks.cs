using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

public enum GuideStyle
{
    Off,
    Plain,
    Levels,
}

/// <summary>A block and its opening line, shared by views of the document. Columns count expanded tabs.</summary>
public readonly record struct CodeBlock(int Opening, int Last, int Column, int Depth);

/// <summary>Reads the language's existing fold ranges and fills gaps from leading whitespace. Keep the
/// scratch space across frames. Even a jump into unparsed text reads only a bounded prefix of nearby lines.</summary>
public sealed class CodeBlocks
{
    internal const int PrefixLength = 256;

    private readonly List<CodeBlock> blocks = [];
    private readonly List<(int Index, string? Terminator)> stack = [];
    private readonly List<int> widths = [];
    private int first;

    public static bool Supports(string? language) => language is not (null or "" or "plaintext" or "ignore" or "gitattributes"
        or "dotenv" or "properties" or "ini" or "csv" or "tsv" or "log" or "diff" or "patch" or "git-commit" or "image" or "font");

    public IReadOnlyList<CodeBlock> Blocks => blocks;

    /// <summary>The nearest enclosing headers, returned in reading order. An opening still on screen
    /// stays in the document alone. The caller supplies the room available in the view, and
    /// <paramref name="hidden"/> counts the outer headers it has no room for.</summary>
    public int Headers(int line, Span<int> destination, out int hidden)
    {
        int count = 0;
        int inner = -1;
        hidden = 0;
        for (int i = blocks.Count - 1; i >= 0; i--)
        {
            CodeBlock block = blocks[i];
            // Two blocks may open on one line, which is one header.
            if (block.Opening >= line || line > block.Last || block.Opening == inner)
            {
                continue;
            }
            inner = block.Opening;
            if (count < destination.Length)
            {
                destination[count++] = block.Opening;
            }
            else
            {
                hidden++;
            }
        }
        destination[..count].Reverse();
        return count;
    }

    public int Width(int line) => widths[line - first];

    public void Read(TextSnapshot text, IReadOnlyList<FoldRegion> folds, string language, int start, int end, int tab)
    {
        first = start;
        widths.Clear();
        stack.Clear();
        blocks.Clear();
        if (!Supports(language))
        {
            return;
        }

        tab = Math.Max(1, tab);
        int from = Math.Max(0, start - 128);
        int visibleStart = text.GetLineStart(start);
        int fold = Sorted.FirstAtOrAfter(folds, static f => f.Start, text.GetLineStart(from));
        // Include enclosing declarations that started above the local window.
        for (int i = 0; i < fold; i++)
        {
            if (folds is FoldList list)
            {
                i = list.NextReaching(i, visibleStart);
                if (i >= fold)
                {
                    break;
                }
            }
            FoldRegion region = folds[i];
            if (Structural(region) && region.End >= visibleStart && region.End <= text.Length && language != "markdown")
            {
                int opening = text.GetLineFromOffset(region.Start);
                Add(opening, text.GetLineFromOffset(region.End), Indent(text, text.GetLine(opening), tab));
            }
        }

        Span<char> buffer = stackalloc char[PrefixLength];
        bool fenced = false;
        string? until = null;
        bool yaml = language is "yaml" or "unity-yaml";
        bool markup = language is "html" or "razor" or "xml" or "xaml" or "msbuild";
        bool braces = language is "csharp" or "json" or "javascript" or "typescript" or "typescriptreact" or "css"
            or "scss" or "less" or "graphql" or "proto" or "gdshader" or "shaderlab" or "hlsl";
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
            while (stack.Count > 0 && blocks[stack[^1].Index].Last < line)
            {
                stack.RemoveAt(stack.Count - 1);
            }
            if (code.IsEmpty)
            {
                continue;
            }
            if (language == "markdown")
            {
                if (code.StartsWith("```") || code.StartsWith("~~~"))
                {
                    fenced = !fenced;
                    Close(line);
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
                continue;
            }
            if (code.StartsWith("//") || code[0] == '#' && language is "csharp" or "python" or "yaml" or "gdscript"
                || language == "csharp" && code.TrimEnd().EndsWith(":"))
            {
                continue;
            }

            code = code.TrimEnd();
            while (stack.Count > 0)
            {
                if (stack[^1].Terminator is { } terminator)
                {
                    // An unfinished shell branch cannot reach past the function that contains it.
                    if (language == "shellscript" && code.SequenceEqual("}"))
                    {
                        CloseOne(line);
                        continue;
                    }
                    if (code.TrimEnd(';').Equals(terminator, StringComparison.OrdinalIgnoreCase))
                    {
                        CloseOne(line);
                    }
                    break;
                }
                CodeBlock top = blocks[stack[^1].Index];
                if (top.Last != int.MaxValue || top.Column < width || (yaml && top.Column == width && code.StartsWith("- ")))
                {
                    break;
                }
                CloseOne(line);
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
            string? closing = language switch
            {
                "sql" when code.Equals("BEGIN", StringComparison.OrdinalIgnoreCase) => "END",
                "shellscript" when code.SequenceEqual("do") || code.EndsWith("; do") => "done",
                "shellscript" when code.SequenceEqual("then") || code.EndsWith("; then") => "fi",
                "vb" when code.StartsWith("If ", StringComparison.OrdinalIgnoreCase) &&
                    code.EndsWith(" Then", StringComparison.OrdinalIgnoreCase) => "End If",
                _ => null,
            };
            bool opens = language == "gherkin" ? code.StartsWith("Feature:") || code.StartsWith("Rule:") ||
                code.StartsWith("Scenario:") || code.StartsWith("Scenario Outline:") || code.StartsWith("Examples:")
                : (braces || markup) ? code[^1] is '{' or '[' || (markup && code[0] == '<' && !code.StartsWith("</") && !code.EndsWith("/>"))
                : language is "python" or "gdscript" ? code[^1] == ':'
                : !code.EndsWith(",") && !code.EndsWith("(") && !code.StartsWith(".");
            if ((opens || last > line) && (stack.Count == 0 || blocks[stack[^1].Index].Column < width || closing is not null))
            {
                int header = line;
                if (line > 0 && code.SequenceEqual("{"))
                {
                    LineSpan previous = text.GetLine(line - 1);
                    if (previous.Length > 0 && Indent(text, previous, tab) == width)
                    {
                        header--;
                    }
                }
                Add(header, last > line ? last : int.MaxValue, width, last > line ? null : closing);
            }
        }
        Close(end + 1);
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

    private void Add(int opening, int last, int column, string? terminator = null)
    {
        stack.Add((blocks.Count, terminator));
        blocks.Add(new(opening, last, column, stack.Count - 1));
    }

    private void Close(int line)
    {
        while (stack.Count > 0)
        {
            CloseOne(line);
        }
    }

    private void CloseOne(int line)
    {
        int index = stack[^1].Index;
        stack.RemoveAt(stack.Count - 1);
        CodeBlock block = blocks[index];
        if (block.Last == int.MaxValue)
        {
            if (line <= block.Opening + 1 && index == blocks.Count - 1)
            {
                blocks.RemoveAt(index);
            }
            else
            {
                blocks[index] = block with { Last = line - 1 };
            }
        }
    }
}
