using System.Text;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A class a stylesheet's rule names in its selector: the class, where its name is written, the rule's selector
/// and declarations as places in the text, and whether it is named after CSS isolation's <c>::deep</c> (in its selector or
/// that of a rule it is nested in), which a scoped stylesheet's rule reaches the components its component renders with.</summary>
public readonly record struct CssClassRule(string Name, int At, int RuleStart, int BodyStart, int BodyEnd, bool Deep = false);

/// <summary>What a stylesheet gives the markup that links it: every class its rules' selectors name, a rule nested in an
/// at-rule (<c>@media</c>, <c>@supports</c>, <c>@layer</c>) or in another rule included, the stylesheets its
/// <c>@import</c>s name, and each place it names a class or an id, or puts one's name together.</summary>
public sealed record CssSheet(string Text, IReadOnlyList<CssClassRule> Rules, IReadOnlyList<string> Imports, StyleNaming Naming)
{
    public static CssSheet Empty { get; } = new(string.Empty, [], [], StyleNaming.None);

    /// <summary>Each class it names, with the rules that name it in the order written.</summary>
    public ILookup<string, CssClassRule> Classes => classes ??= Rules.ToLookup(r => r.Name, StringComparer.Ordinal);

    private ILookup<string, CssClassRule>? classes;

    /// <summary>A rule as a person reads it: its selector, then each declaration on a line of its own, the declarations cut
    /// at <paramref name="most"/>, each at <paramref name="widest"/> characters when given.</summary>
    public string Describe(CssClassRule rule, int most = 12, int? widest = null)
    {
        StringBuilder shown = new();
        shown.Append(Squeezed(Text.AsSpan(rule.RuleStart, rule.BodyStart - rule.RuleStart - 1))).Append(" {");
        int count = 0;
        foreach (string declaration in CssRules.Declarations(Text.AsSpan(rule.BodyStart, rule.BodyEnd - rule.BodyStart)))
        {
            if (++count > most)
            {
                shown.Append("\n    …");
                break;
            }
            int colon = declaration.IndexOf(':', StringComparison.Ordinal);
            string line = colon < 0 ? declaration : $"{declaration[..colon].TrimEnd()}: {declaration[(colon + 1)..].TrimStart()}";
            shown.Append("\n    ").Append(widest is { } cut && line.Length > cut ? TextCuts.To(line, cut) : line + ";");
        }
        return shown.Append("\n}").ToString();
    }

    /// <summary>Text with each run of whitespace one space, trimmed.</summary>
    private static string Squeezed(ReadOnlySpan<char> text)
    {
        StringBuilder squeezed = new(text.Length);
        bool space = false;
        foreach (char c in text.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                space = true;
                continue;
            }
            if (space && squeezed.Length > 0)
            {
                squeezed.Append(' ');
            }
            space = false;
            squeezed.Append(c);
        }
        return squeezed.ToString();
    }
}

/// <summary>Reads a stylesheet's rules without a CSS engine: comments, strings and an unquoted <c>url(…)</c> passed over, a
/// selector read from the end of the rule, at-rule or declaration before it to its '{', its classes the names after each
/// '.' and an attribute selector's (<c>[class~="name"]</c>), <c>@scope</c>'s own selectors' too, escapes read as CSS reads
/// them (<c>.md\:flex</c> is <c>md:flex</c>); a keyframe's steps and a custom property's block are passed over. SCSS's and
/// Less's line comments, interpolation, <c>@extend</c> and mixin calls are read as theirs. Pure, and one pass over
/// the text whatever it holds (<see cref="Reader"/>).</summary>
public static partial class CssRules
{
    /// <summary>At-rules whose block holds rules, as <c>@media</c>'s does; any other's block is passed over.</summary>
    private static readonly HashSet<string> Grouping = new(StringComparer.OrdinalIgnoreCase) { "media", "supports", "layer", "container", "document", "scope", "starting-style" };

    /// <summary>At-rules whose block holds none, in SCSS and Less, where a mixin's, a condition's or a loop's does.</summary>
    private static readonly HashSet<string> Holding = new(StringComparer.OrdinalIgnoreCase)
    {
        "font-face", "keyframes", "-webkit-keyframes", "-moz-keyframes", "-o-keyframes", "page", "property", "counter-style", "font-feature-values", "font-palette-values", "view-transition", "function",
    };

    /// <summary>At-rules whose own words are selectors: CSS's, SCSS's, and CSS nesting's first form.</summary>
    private static readonly HashSet<string> Selecting = new(StringComparer.OrdinalIgnoreCase) { "scope", "at-root", "nest" };

    public static CssSheet Read(string css, StyleSyntax syntax = StyleSyntax.Css, StyleReading? reading = null) => new Reader(css, syntax, reading ?? new StyleReading()).Read();

    /// <summary>What a selector alone names, as a script gives one.</summary>
    public static StyleNaming Selected(string selector, StyleReading? reading = null)
    {
        Reader reader = new(selector, StyleSyntax.Css, reading ?? new StyleReading());
        reader.Selector(0, selector.Length, new Block(false, []), null);
        return reader.Naming;
    }

    /// <summary>Whether the '(' at a place opens a <c>url(…)</c> without quotes, whose text is an address, not CSS.</summary>
    private static bool UnquotedUrl(string css, int at)
    {
        if (at < 3 || !css.AsSpan(at - 3, 3).Equals("url", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        ReadOnlySpan<char> value = css.AsSpan(at + 1).TrimStart();
        return value.Length == 0 || value[0] is not ('"' or '\'');
    }

    /// <summary>Whether what comes before a '{' is a custom property's name, whose value a block may be: no selector.</summary>
    private static bool CustomProperty(ReadOnlySpan<char> head) => head.StartsWith("--") && head.Contains(':');

    /// <summary>The declarations of a rule's block, each trimmed, a nested block left out.</summary>
    public static IEnumerable<string> Declarations(ReadOnlySpan<char> body)
    {
        List<string> found = [];
        int depth = 0;
        int start = 0;
        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (c is '"' or '\'')
            {
                int end = body[(i + 1)..].IndexOf(c);
                i = end < 0 ? body.Length : i + 1 + end;
                continue;
            }
            if (c == '/' && i + 1 < body.Length && body[i + 1] == '*')
            {
                int end = body[(i + 2)..].IndexOf("*/");
                i = end < 0 ? body.Length : i + 3 + end;
                continue;
            }
            if (c is '(' or '{')
            {
                depth++;
            }
            else if (c is ')' or '}' && depth > 0)
            {
                depth--;
                if (c == '}' && depth == 0)
                {
                    start = i + 1;
                }
            }
            else if (c == ';' && depth == 0)
            {
                Add(body[start..i]);
                start = i + 1;
            }
        }
        Add(body[start..]);
        return found;

        void Add(ReadOnlySpan<char> declaration)
        {
            ReadOnlySpan<char> trimmed = declaration.Trim();
            if (trimmed.Length > 0)
            {
                found.Add(trimmed.ToString());
            }
        }
    }

    /// <summary>The end of the characters of a name from a place, escapes passed over whole.</summary>
    private static int Run(string css, int at, int limit)
    {
        while (at < limit && (char.IsAsciiLetterOrDigit(css[at]) || css[at] is '-' or '_' or '\\' || css[at] > 0x7F))
        {
            at += css[at] == '\\' ? 2 : 1;
        }
        return Math.Min(at, limit);
    }

    /// <summary>A CSS identifier from <paramref name="at"/>, its escapes read, and where it ends; empty for none (a number's
    /// '.').</summary>
    public static (string Name, int End) Name(string css, int at, int limit)
    {
        StringBuilder? read = null;
        int i = at;
        while (i < limit)
        {
            char c = css[i];
            if (c == '\\' && i + 1 < limit)
            {
                read ??= new StringBuilder(css, at, i - at, 64);
                i = Escape(css, i + 1, limit, read);
                continue;
            }
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' || c > 0x7F))
            {
                break;
            }
            read?.Append(c);
            i++;
        }
        string name = read?.ToString() ?? css[at..i];
        // An identifier starts with a letter, '_', '-' or an escape: '.5' and '.-5' are numbers'.
        bool number = i > at && css[at] != '\\' && (char.IsAsciiDigit(css[at]) || (css[at] == '-' && i > at + 1 && char.IsAsciiDigit(css[at + 1])));
        return name.Length == 0 || name == "-" || number ? (string.Empty, i) : (name, i);
    }

    /// <summary>One escape after its backslash read into <paramref name="read"/>: up to six hex digits and a space after
    /// them, or the one character; where it ends.</summary>
    private static int Escape(string css, int at, int limit, StringBuilder read)
    {
        int i = at;
        while (i < limit && i - at < 6 && char.IsAsciiHexDigit(css[i]))
        {
            i++;
        }
        if (i == at)
        {
            read.Append(css[at]);
            return at + 1;
        }
        int code = int.Parse(css.AsSpan(at, i - at), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
        read.Append(code is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32(code) : "�");
        return i < limit && css[i] == ' ' ? i + 1 : i;
    }

    private static string AtName(ReadOnlySpan<char> head)
    {
        int end = 0;
        while (end < head.Length && (char.IsAsciiLetterOrDigit(head[end]) || head[end] == '-'))
        {
            end++;
        }
        return head[..end].ToString();
    }

    /// <summary>The stylesheet an <c>@import</c> names, by <c>url(…)</c> or a string; null for another statement.</summary>
    private static string? Import(ReadOnlySpan<char> statement)
    {
        ReadOnlySpan<char> text = statement.Trim();
        if (!text.StartsWith("@import", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        text = text[7..].TrimStart();
        if (text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            int close = text.IndexOf(')');
            if (close < 0)
            {
                return null;
            }
            text = text[4..close].Trim();
        }
        if (text.Length >= 2 && text[0] is '"' or '\'')
        {
            int close = text[1..].IndexOf(text[0]);
            text = close < 0 ? [] : text[1..(close + 1)];
        }
        else
        {
            int space = text.IndexOfAny(' ', '\t');
            text = space < 0 ? text : text[..space];
        }
        return text.Length > 0 ? text.ToString() : null;
    }
}
