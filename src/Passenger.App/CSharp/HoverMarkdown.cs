using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>A hover's Markdown as language servers write it, read once for the window's card (its words) and an agent (its
/// text): fenced code apart from the prose between it, and in a line of prose, outside a code span, a backslash before
/// punctuation and a character reference (<see cref="XmlEntities"/>, and <c>&amp;nbsp;</c>) read as the character each
/// stands for, a code span's characters as written, a link to a symbol as its words, and neither an image nor a data URI's
/// bytes, which are no words. A hover of plain text is read as written (<see cref="ByKind"/>).</summary>
internal static partial class HoverMarkdown
{
    /// <summary>The first of the Private Use Area's characters, which no Markdown mark is, that a line's parts are held as
    /// while its marks are read (<see cref="Held"/>).</summary>
    private const char FirstHeld = '';

    private const char LastHeld = '';

    /// <summary>Whether what a server documents is plain text: of the kind <c>plaintext</c>, or a bare string where the
    /// protocol makes one plain (<paramref name="bareIsPlain"/>: a completion item's, a signature's, an inlay hint's
    /// tooltip; a hover's bare string is Markdown); any other is Markdown.</summary>
    public static bool IsPlain(JsonElement contents, bool bareIsPlain = false) =>
        contents.ValueKind == JsonValueKind.String ? bareIsPlain : JsonMembers.Text(contents, "kind") == "plaintext";

    /// <summary>A hover's text as its blocks, by its kind (<see cref="IsPlain"/>): plain text one block of its lines as
    /// written, Markdown its fenced code and the prose between (<see cref="Blocks"/>), each line of prose as the card shows
    /// it (<paramref name="words"/>, <see cref="Words"/>) or as an agent reads it (<see cref="Text"/>); no data URI's bytes.</summary>
    public static IEnumerable<(IReadOnlyList<string> Lines, bool Code, string Info)> ByKind(string text, bool plain, bool words)
    {
        if (plain)
        {
            yield return (Dataless(text).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'), false, string.Empty);
            yield break;
        }
        Func<string, string> read = words ? Words : Text;
        foreach ((IReadOnlyList<string> lines, bool code, string info) in Blocks(text))
        {
            yield return (code ? lines : [.. lines.Select(read)], code, info);
        }
    }

    /// <summary>The Markdown's fenced blocks of code and the prose between them, in order, each as its lines, the fences'
    /// own lines left out, a block of code with the word its fence names its language by (empty for none) and without the
    /// indentation all its lines begin with (<see cref="Unindented"/>).</summary>
    public static IEnumerable<(IReadOnlyList<string> Lines, bool Code, string Info)> Blocks(string markdown)
    {
        bool code = false;
        string info = string.Empty;
        List<string> block = [];
        foreach (string line in markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (line.TrimStart() is var fence && fence.StartsWith("```", StringComparison.Ordinal))
            {
                yield return (code ? Unindented(block) : block, code, info);
                block = [];
                code = !code;
                info = code ? fence.TrimStart('`').Trim() : string.Empty;
                continue;
            }
            block.Add(line);
        }
        yield return (block, code, info);
    }

    /// <summary>A block of code's lines without the indentation every line but a blank one begins with, as a documentation
    /// comment's code is written indented under its tag; as they are where none is shared.</summary>
    private static IReadOnlyList<string> Unindented(List<string> lines)
    {
        string? shared = null;
        foreach (string line in lines.Where(l => l.Trim().Length > 0))
        {
            string indent = line[..(line.Length - line.TrimStart(' ', '\t').Length)];
            shared = shared is null ? indent : shared[..shared.AsSpan().CommonPrefixLength(indent)];
        }
        return shared is { Length: > 0 } cut
            ? [.. lines.Select(l => l.StartsWith(cut, StringComparison.Ordinal) ? l[cut.Length..] : l.TrimStart(' ', '\t'))]
            : lines;
    }

    /// <summary>Documentation's first paragraph, plain text's or Markdown's: its lines up to the first blank line or fenced
    /// code, the blank lines before it left out; empty where it begins with code.</summary>
    public static string FirstParagraph(string text)
    {
        List<string> kept = [];
        foreach (string line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            bool blank = string.IsNullOrWhiteSpace(line);
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || (blank && kept.Count > 0))
            {
                break;
            }
            if (!blank)
            {
                kept.Add(line);
            }
        }
        return string.Join('\n', kept).TrimEnd();
    }

    /// <summary>A line of prose as the card shows it: a link as its words, emphasis and a code span's backticks taken out.</summary>
    public static string Words(string line) => Read(line, words: true);

    /// <summary>A line of prose as an agent reads it: a code span, a link and emphasis as written.</summary>
    public static string Text(string line) => Read(line, words: false);

    /// <summary>Plain text without a data URI's bytes.</summary>
    public static string Dataless(string text) => DataUri().Replace(text, string.Empty);

    private static string Read(string line, bool words)
    {
        line = line.TrimEnd();
        List<string> held = [];
        if (Held(line, words, held) is not { } marked)
        {
            // More parts than the Area has characters: read with Markdown's marks left in.
            return Imageless(Held(line, words, null)!);
        }
        string shown = SymbolLink().Replace(Imageless(marked), "$1");
        if (words)
        {
            shown = MarkdownItalic().Replace(MarkdownLink().Replace(shown, "$1")
                .Replace("**", string.Empty, StringComparison.Ordinal)
                .Replace("__", string.Empty, StringComparison.Ordinal), "$1$2");
        }
        return Released(shown, held);
    }

    /// <summary>The line with each code span, escaped character, character reference and character of the Private Use Area
    /// held as one character of that Area (<see cref="FirstHeld"/>), <paramref name="held"/> what each stands for: a code
    /// span as written, or its code alone for <paramref name="words"/>; with no list, each put as it stands for. Null where
    /// the line has more such parts than the Area has characters.</summary>
    private static string? Held(string line, bool words, List<string>? held)
    {
        StringBuilder marked = new(line.Length);
        // The lengths of the runs of backticks found to close no span from where they were looked for on.
        HashSet<int> unclosed = [];
        int i = 0;
        while (i < line.Length)
        {
            char c = line[i];
            string? meant = null;
            int length = 1;
            if (c == '`')
            {
                length = Run(line, i);
                int close = unclosed.Contains(length) ? -1 : Closing(line, i + length, length);
                if (close < 0)
                {
                    unclosed.Add(length);
                }
                else
                {
                    meant = words ? Code(line[(i + length)..close]) : line[i..(close + length)];
                    length = close + length - i;
                }
            }
            else if (c == '\\' && i + 1 == line.Length)
            {
                // Markdown's line break.
                meant = string.Empty;
            }
            else if (c == '\\' && char.IsAscii(line[i + 1]) && (char.IsPunctuation(line[i + 1]) || char.IsSymbol(line[i + 1])))
            {
                meant = line[i + 1].ToString();
                length = 2;
            }
            else if (c == '&' && Reference(line, i, out int written) is { } named)
            {
                meant = named;
                length = written;
            }
            else if (c is >= FirstHeld and <= LastHeld)
            {
                meant = c.ToString();
            }
            if (meant is null)
            {
                marked.Append(line, i, length);
            }
            else if (held is null)
            {
                marked.Append(meant);
            }
            else if (held.Count > LastHeld - FirstHeld)
            {
                return null;
            }
            else
            {
                marked.Append((char)(FirstHeld + held.Count));
                held.Add(meant);
            }
            i += length;
        }
        return marked.ToString();
    }

    /// <summary>The line with what each held character stands for in its place (<see cref="Held"/>).</summary>
    private static string Released(string marked, List<string> held)
    {
        if (held.Count == 0)
        {
            return marked;
        }
        StringBuilder text = new(marked.Length);
        foreach (char c in marked)
        {
            int index = c - FirstHeld;
            if (index >= 0 && index < held.Count)
            {
                text.Append(held[index]);
            }
            else
            {
                text.Append(c);
            }
        }
        return text.ToString();
    }

    /// <summary>How many backticks run from <paramref name="at"/>.</summary>
    private static int Run(string line, int at)
    {
        int end = at;
        while (end < line.Length && line[end] == '`')
        {
            end++;
        }
        return end - at;
    }

    /// <summary>Where a run of exactly <paramref name="ticks"/> backticks from <paramref name="from"/> on begins, which
    /// closes a code span opened by as many; -1 where none does.</summary>
    private static int Closing(string line, int from, int ticks)
    {
        int at = line.IndexOf('`', from);
        while (at >= 0)
        {
            int run = Run(line, at);
            if (run == ticks)
            {
                return at;
            }
            at = line.IndexOf('`', at + run);
        }
        return -1;
    }

    /// <summary>A code span's code: a space taken off each end where both have one and it is not all spaces.</summary>
    private static string Code(string span) =>
        span.Length >= 2 && span[0] == ' ' && span[^1] == ' ' && span.AsSpan().ContainsAnyExcept(' ') ? span[1..^1] : span;

    /// <summary>The characters a character reference at <paramref name="at"/> names, <c>&amp;nbsp;</c> a space.</summary>
    private static string? Reference(string line, int at, out int length)
    {
        const string Nbsp = "&nbsp;";
        if (string.CompareOrdinal(line, at, Nbsp, 0, Nbsp.Length) == 0)
        {
            length = Nbsp.Length;
            return " ";
        }
        return XmlEntities.ReferenceAt(line, at, out length);
    }

    /// <summary>A line without its images and data URIs, and without the space one began it with.</summary>
    private static string Imageless(string line)
    {
        string without = Dataless(MarkdownImage().Replace(line, string.Empty));
        return without.Length != line.Length && line.TrimStart().StartsWith("![", StringComparison.Ordinal) ? without.TrimStart() : without;
    }

    /// <summary>Markdown's _italic_ and *italic* (TypeScript's *@param*), shown as their words.</summary>
    [GeneratedRegex(@"(?<!\w)_([^_\n]+)_(?!\w)|(?<![\w*])\*(\S(?:[^*\n]*\S)?)\*(?![\w*])")]
    private static partial Regex MarkdownItalic();

    /// <summary>A Markdown image and the blanks after it, which words cannot show (the CSS server's Baseline icon).</summary>
    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)[ \t]*")]
    private static partial Regex MarkdownImage();

    /// <summary>A Markdown link, shown as its words (the CSS server's MDN Reference).</summary>
    [GeneratedRegex(@"\[([^\]]+)\]\([^)\s]*\)")]
    private static partial Regex MarkdownLink();

    /// <summary>A link to a symbol a C# card's documentation names, which says nothing past its words.</summary>
    [GeneratedRegex(@"\[([^\]]+)\]\(" + Roslyn.Extension.SymbolLinks.Scheme + @":[^)\s]*\)")]
    private static partial Regex SymbolLink();

    /// <summary>A data URI's base64 bytes.</summary>
    [GeneratedRegex(@"\bdata:[\w.+/-]*(?:;[\w.+=-]+)*;base64,[A-Za-z0-9+/=]+")]
    private static partial Regex DataUri();
}
