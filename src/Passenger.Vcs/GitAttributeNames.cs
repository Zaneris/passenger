using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>An attribute a .gitattributes sets: its name, who reads it, what it does, the values it takes where they are
/// few with what each does, and whether its values are drivers git's configuration declares (<c>diff=</c>, <c>merge=</c>,
/// <c>filter=</c>) or a number.</summary>
public sealed record GitAttribute(string Name, Words From, Words Said, IReadOnlyList<(string Value, Words Said)> Values, string? Driver = null, bool Number = false);

/// <summary>The attributes a .gitattributes sets that git reads, as its documentation (gitattributes(5)) names them, and
/// those GitHub's Linguist reads, each in Passenger's words; the diff and merge drivers git has built in; and a file's
/// lines as git reads them: a pattern, then attributes set (<c>text</c>), unset (<c>-text</c>), left unspecified
/// (<c>!text</c>) or given a value (<c>eol=lf</c>), a <c>[attr]</c> line defining a macro, <c>#</c> a comment.</summary>
public static class GitAttributeNames
{
    private static readonly Words Git = Words.Verbatim("git");
    private static readonly Words Linguist = GitWords.LinguistsAttribute;

    /// <summary>The configuration sections that declare each kind of driver.</summary>
    public const string Diff = "diff";
    public const string Merge = "merge";
    public const string Filter = "filter";

    /// <summary>The diff drivers git has built in, which find the function or section a change is in.</summary>
    public static readonly IReadOnlyList<(string Value, Words Said)> DiffDrivers =
    [
        ("ada", Words.Verbatim("Ada")), ("bash", GitWords.DriverBash), ("bibtex", GitWords.DriverBibtex), ("cpp", GitWords.DriverCpp), ("csharp", Words.Verbatim("C#")),
        ("css", Words.Verbatim("CSS")), ("dts", GitWords.DriverDevicetree), ("elixir", Words.Verbatim("Elixir")), ("fortran", Words.Verbatim("Fortran")),
        ("fountain", GitWords.DriverFountain), ("golang", Words.Verbatim("Go")), ("html", GitWords.DriverHtml), ("java", Words.Verbatim("Java")),
        ("kotlin", Words.Verbatim("Kotlin")), ("markdown", Words.Verbatim("Markdown")), ("matlab", GitWords.DriverMatlab), ("objc", Words.Verbatim("Objective-C")),
        ("pascal", GitWords.DriverPascal), ("perl", Words.Verbatim("Perl")), ("php", Words.Verbatim("PHP")), ("python", Words.Verbatim("Python")),
        ("ruby", Words.Verbatim("Ruby")), ("rust", Words.Verbatim("Rust")), ("scheme", Words.Verbatim("Scheme")), ("tex", Words.Verbatim("LaTeX")),
    ];

    /// <summary>The merge drivers git has built in.</summary>
    public static readonly IReadOnlyList<(string Value, Words Said)> MergeDrivers =
        [("text", GitWords.MergeText), ("binary", GitWords.MergeBinary), ("union", GitWords.MergeUnion)];

    /// <summary>The attributes, git's first.</summary>
    public static readonly IReadOnlyList<GitAttribute> All =
    [
        new("text", Git, GitWords.AttrText, [("auto", GitWords.TextAuto)]),
        new("eol", Git, GitWords.AttrEol, [("lf", GitWords.LfBreaks), ("crlf", GitWords.CrlfBreaks)]),
        new("binary", Git, GitWords.AttrBinary, []),
        new("diff", Git, GitWords.AttrDiff, DiffDrivers, Diff),
        new("merge", Git, GitWords.AttrMerge, MergeDrivers, Merge),
        new("filter", Git, GitWords.AttrFilter, [], Filter),
        new("working-tree-encoding", Git, GitWords.AttrTreeEncoding,
            [("UTF-16", GitWords.Utf16Bom), ("UTF-16LE-BOM", GitWords.Utf16LeBom), ("UTF-16BE", GitWords.Utf16Be), ("UTF-16LE", GitWords.Utf16Le),
                ("SHIFT-JIS", Words.Verbatim("Shift JIS"))]),
        new("ident", Git, GitWords.AttrIdent, []),
        new("whitespace", Git, GitWords.AttrWhitespace,
            [("blank-at-eol", GitWords.BlankAtEol), ("space-before-tab", GitWords.SpaceBeforeTab), ("indent-with-non-tab", GitWords.IndentWithNonTab),
                ("tab-in-indent", GitWords.TabInIndent), ("blank-at-eof", GitWords.BlankAtEof), ("trailing-space", GitWords.TrailingSpace), ("cr-at-eol", GitWords.CrAtEol)]),
        new("conflict-marker-size", Git, GitWords.AttrConflictMarkerSize, [], Number: true),
        new("export-ignore", Git, GitWords.AttrExportIgnore, []),
        new("export-subst", Git, GitWords.AttrExportSubst, []),
        new("delta", Git, GitWords.AttrDelta, []),
        new("encoding", Git, GitWords.AttrEncoding, [("UTF-8", Words.Verbatim("UTF-8"))]),
        new("crlf", Git, GitWords.AttrCrlf, [("input", GitWords.LfBreaks)]),
        new("linguist-vendored", Linguist, GitWords.AttrVendored, [("true", GitWords.Vendored), ("false", GitWords.NotVendored)]),
        new("linguist-generated", Linguist, GitWords.AttrGenerated, [("true", GitWords.Generated), ("false", GitWords.NotGenerated)]),
        new("linguist-documentation", Linguist, GitWords.AttrDocumentation, [("true", GitWords.Documentation), ("false", GitWords.NotDocumentation)]),
        new("linguist-detectable", Linguist, GitWords.AttrDetectable, [("true", GitWords.Counted), ("false", GitWords.NotCounted)]),
        new("linguist-language", Linguist, GitWords.AttrLanguage, []),
    ];

    /// <summary>An attribute by name; null for one neither git nor Linguist reads.</summary>
    public static GitAttribute? Of(string name) => All.FirstOrDefault(a => a.Name == name);

    /// <summary>An attribute a line sets: whether it is unset (<c>-</c>) or left unspecified (<c>!</c>), where its name
    /// starts and ends, and where its value starts and ends after its <c>=</c> (none for one with no value).</summary>
    public readonly record struct Written(char Mark, int Start, int End, int ValueStart, int ValueEnd)
    {
        public bool Valued => ValueStart >= 0;
    }

    /// <summary>A line of a .gitattributes as git reads it: where its pattern is (a macro's name for <c>[attr]</c>), whether
    /// it defines a macro, and its attributes; null for a blank line or a comment.</summary>
    public sealed record Line(int PatternStart, int PatternEnd, bool Macro, IReadOnlyList<Written> Attributes);

    /// <summary>The line of a .gitattributes's text from <paramref name="start"/> to <paramref name="end"/> as git reads it.</summary>
    public static Line? Read(string text, int start, int end)
    {
        int at = start;
        while (at < end && text[at] is ' ' or '\t')
        {
            at++;
        }
        if (at >= end || text[at] == '#')
        {
            return null;
        }
        int patternStart = at;
        if (text[at] == '"')
        {
            at++;
            while (at < end && text[at] != '"')
            {
                at += text[at] == '\\' ? 2 : 1;
            }
            at = Math.Min(at + 1, end);
        }
        else
        {
            while (at < end && text[at] is not (' ' or '\t'))
            {
                at++;
            }
        }
        int patternEnd = at;
        bool macro = text.AsSpan(patternStart, patternEnd - patternStart).StartsWith("[attr]", StringComparison.Ordinal);
        List<Written> attributes = [];
        while (at < end)
        {
            while (at < end && text[at] is ' ' or '\t')
            {
                at++;
            }
            if (at >= end)
            {
                break;
            }
            int wordStart = at;
            while (at < end && text[at] is not (' ' or '\t'))
            {
                at++;
            }
            char mark = text[wordStart] is '-' or '!' ? text[wordStart] : '\0';
            int nameStart = mark == '\0' ? wordStart : wordStart + 1;
            int equals = text.IndexOf('=', nameStart, at - nameStart);
            attributes.Add(equals < 0 ? new Written(mark, nameStart, at, -1, -1) : new Written(mark, nameStart, equals, equals + 1, at));
        }
        return new Line(macro ? patternStart + "[attr]".Length : patternStart, patternEnd, macro, attributes);
    }

    /// <summary>Why a value a line gives an attribute is no value git reads it by: an <c>eol</c> other than lf or crlf, or a
    /// diff or merge driver neither built in nor declared in git's configuration (<paramref name="declared"/>, each by its
    /// kind and name, null where it could not be read); null where git reads it.</summary>
    public static Words? Problem(string name, string value, IReadOnlySet<(string Kind, string Name)>? declared)
    {
        if (name == "eol")
        {
            return Of(name)!.Values.Any(v => v.Value == value) ? null : GitWords.EolTakes(Words.Verbatim(value));
        }
        if (name is Diff or Merge && declared is not null)
        {
            IReadOnlyList<(string Value, Words Said)> builtIn = name == Diff ? DiffDrivers : MergeDrivers;
            return builtIn.Any(d => d.Value == value) || declared.Contains((name, value)) ? null : GitWords.NoDriver(Words.Verbatim(name), Words.Verbatim(value));
        }
        return null;
    }
}
