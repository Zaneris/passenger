using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>What a script says of a page's classes and ids: the stylesheets it imports, a CSS module's by the name it is
/// imported as, and the names its strings give.</summary>
public sealed record ScriptNaming(StyleNaming Naming, IReadOnlyList<(string Address, string? Binding)> Sheets);

/// <summary>Reads what JavaScript or TypeScript says of classes and ids without a parser: its strings outside comments, each by
/// where it stands. One given to what takes a class (<c>classList.add</c>, <c>className =</c>, a class list's builder), a
/// selector (<c>querySelector</c>, jQuery's <c>$</c>) or an id (<c>getElementById</c>) names them, as markup written in a
/// string does; any other string that could be a name, and one a name is put together from (<c>'card-' + kind</c>,
/// <c>`card-${kind}`</c>), may. Pure, and one pass over the text whatever it holds (<see cref="Reader"/>).</summary>
public static partial class ScriptNames
{
    /// <summary>The extensions of the scripts read.</summary>
    private static readonly string[] Scripts = [".js", ".mjs", ".cjs", ".jsx", ".ts", ".mts", ".cts", ".tsx"];

    /// <summary>What takes classes: the DOM's, jQuery's, and the builders of a class list.</summary>
    private static readonly HashSet<string> ClassCalls = new(StringComparer.Ordinal)
    {
        "getElementsByClassName", "addClass", "removeClass", "toggleClass", "hasClass", "clsx", "classnames", "classNames", "cx", "cn", "twMerge",
    };

    /// <summary>What takes a selector.</summary>
    private static readonly HashSet<string> SelectorCalls = new(StringComparer.Ordinal) { "querySelector", "querySelectorAll", "closest", "matches", "$", "jQuery" };

    /// <summary>The methods of a <c>classList</c>.</summary>
    private static readonly HashSet<string> ListCalls = new(StringComparer.Ordinal) { "add", "remove", "toggle", "contains", "replace" };

    /// <summary>The words a value comes after, so a '/' there begins a regular expression.</summary>
    private static readonly HashSet<string> BeforeValues = new(StringComparer.Ordinal)
    {
        "return", "typeof", "case", "in", "of", "delete", "void", "throw", "new", "else", "do", "yield", "await", "default",
    };

    public static bool IsScript(string path) => PathNames.HasExtension(path, Scripts) && !path.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase);

    public static ScriptNaming Read(string script, StyleReading? reading = null) => new Reader(script, reading ?? new StyleReading()).Read();

    /// <summary>Where a name of a CSS module a script imports as <paramref name="binding"/> is read from it
    /// (<c>styles.card</c>, <c>styles['card-title']</c>, <c>styles.cardTitle</c>).</summary>
    public static IReadOnlyList<(int Start, int Length)> ModuleUses(string script, string binding, string name, StyleReading? reading = null)
    {
        string camel = Camel().Replace(name, m => m.Groups[1].Value.ToUpperInvariant());
        List<(int, int)> uses = [];
        int next = 0;
        while (next < script.Length && script.IndexOf(binding, next, StringComparison.Ordinal) is var at and >= 0)
        {
            int after = at + binding.Length;
            (int start, int end, int past) = at > 0 && (IsWord(script[at - 1]) || script[at - 1] == '.') ? (after, after, after) : MemberAfter(script, after);
            reading?.Over(past - next);
            if (script.AsSpan(start, end - start) is var member && (member.SequenceEqual(name) || member.SequenceEqual(camel)))
            {
                uses.Add((at, past - at));
            }
            next = after;
        }
        return uses;
    }

    /// <summary>The member read of what is written up to a place, by a dot or by its text in brackets: where its name is, empty
    /// for none, and past what was read.</summary>
    private static (int Start, int End, int Past) MemberAfter(string script, int at)
    {
        int from = Blank(script, at);
        bool optional = script.AsSpan(from).StartsWith("?.");
        bool dotted = optional || (from < script.Length && script[from] == '.');
        from = dotted ? Blank(script, from + (optional ? 2 : 1)) : from;
        if (from < script.Length && script[from] == '[')
        {
            int quote = Blank(script, from + 1);
            int length = quote < script.Length && script[quote] is '"' or '\'' or '`' ? script.AsSpan(quote + 1).IndexOfAny("'\"`\r\n") : -1;
            int close = quote + 1 + length;
            int bracket = length > 0 && script[close] == script[quote] ? Blank(script, close + 1) : script.Length;
            return bracket < script.Length && script[bracket] == ']' ? (quote + 1, close, bracket + 1) : (at, at, Math.Min(Math.Max(quote, close), script.Length));
        }
        int to = from;
        while (dotted && to < script.Length && IsWord(script[to]))
        {
            to++;
        }
        return (from, to, to);
    }

    /// <summary>Past the white space at a place.</summary>
    private static int Blank(string text, int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at]))
        {
            at++;
        }
        return at;
    }

    private static bool IsWord(char c) => WordCharacters.IsWord(c) || c == '$';

    [GeneratedRegex(@"-([a-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex Camel();
}
