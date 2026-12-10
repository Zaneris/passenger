using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.Xaml.Dialects;

/// <summary>The C# of one of MAUI's expressions in XAML as its source generator reads it, from the attribute's value as the
/// file writes it, in the generator's steps: what stands between its braces (after <c>{=</c> for an explicit one), trimmed,
/// its character references read; the operator words MAUI takes for what XML would escape (<c>AND</c>, <c>OR</c>,
/// <c>LT</c>, <c>GT</c>, <c>LTE</c>, <c>GTE</c>, each between spaces) as C#'s operators; a conditional written straight
/// into an interpolation's hole put in parentheses; each single-quoted string a double-quoted one; then, in turn until
/// nothing changes, each prefixed type the generator reads as one written as a C# name, and a hole whose code names an
/// alias's member at its top (<c>global::App.Helper.Name</c>) put in parentheses before its alignment or format, whether
/// C# then compiles it or not. Each step keeps where each character of its text came from, so a place in the code is a place in the value.
/// A value still being typed may lack its closing brace.</summary>
public sealed class MauiExpressionCode
{
    private static readonly (string Word, string Operator)[] Words = [("AND", "&&"), ("OR", "||"), ("LTE", "<="), ("GTE", ">="), ("LT", "<"), ("GT", ">")];

    /// <summary>For each character of the code, and its end, where what it stands for starts in the value, and where that
    /// ends. The code may take the value's parts in another order (an attached property's read), so neither is sorted.</summary>
    private readonly int[] written;
    private readonly int[] writtenEnd;

    private MauiExpressionCode(string code, int[] written, int[] writtenEnd)
    {
        Code = code;
        this.written = written;
        this.writtenEnd = writtenEnd;
        Start = written.Min();
    }

    public string Code { get; }

    /// <summary>Where in the value the code starts: the first place any of it is written.</summary>
    public int Start { get; }

    /// <summary>Where in the value the code ends.</summary>
    public int End => written[^1];

    /// <summary>Where in the value a place of the code is written.</summary>
    public int WrittenAt(int code) => written[Math.Clamp(code, 0, written.Length - 1)];

    /// <summary>Where in the value a stretch of the code is written: from the first place any of its characters stands for
    /// to the end of the last, however the code orders them; an empty stretch at its place.</summary>
    public (int Start, int End) WrittenOver(int start, int end)
    {
        start = Math.Clamp(start, 0, written.Length - 1);
        end = Math.Clamp(end, start, written.Length - 1);
        if (end == start)
        {
            return (written[start], written[start]);
        }
        (int first, int last) = (written[start], writtenEnd[start]);
        for (int k = start + 1; k < end; k++)
        {
            (first, last) = (Math.Min(first, written[k]), Math.Max(last, writtenEnd[k]));
        }
        return (first, last);
    }

    /// <summary>The place in the code a place in the value comes to: before the character written there, or after the one
    /// written just before it; where the code takes those two apart, beside the one that is a name's, as a caret at a
    /// name's edge is in the name. Else before the character written first after it, else the code's end.</summary>
    public int CodeAt(int value)
    {
        // Looked through in turn: the code's places are in the value's order only where it reorders nothing.
        int at = -1;
        int after = -1;
        int next = -1;
        for (int c = 0; c < written.Length - 1; c++)
        {
            if (written[c] == value && at < 0)
            {
                at = c;
            }
            else if (writtenEnd[c] == value && written[c] < value)
            {
                after = c;
            }
            if (written[c] > value && (next < 0 || written[c] < written[next]))
            {
                next = c;
            }
        }
        if (at >= 0 && (after < 0 || after + 1 == at || SyntaxFacts.IsIdentifierPartCharacter(Code[at]) || !SyntaxFacts.IsIdentifierPartCharacter(Code[after])))
        {
            return at;
        }
        return after >= 0 ? after + 1 : next >= 0 ? next : Code.Length;
    }

    /// <summary>The code of a value that opens with a brace (a markup extension's or an expression's), as written between
    /// its quotes, a type named by its XAML prefix (<c>local:Helper</c>) written as <paramref name="types"/> names it in C#
    /// (<c>global::App.Helper</c>) where the generator reads a type (asking <paramref name="scope"/>), an attached property
    /// read from an element (<c>label.(Grid.Row)</c>) as its getter's call (<c>Grid.GetRow(label)</c>), as the generator
    /// writes both; null for any other value, and for <c>{}</c>, which escapes a brace.</summary>
    public static MauiExpressionCode? Of(string raw, IReadOnlyDictionary<string, string>? types = null, MauiExpressionScope? scope = null)
    {
        Step decoded = Decoded(raw);
        string text = decoded.Text;
        int start = 0;
        while (start < text.Length && char.IsWhiteSpace(text[start]))
        {
            start++;
        }
        if (start >= text.Length || text[start] != '{' || (start + 1 < text.Length && text[start + 1] == '}'))
        {
            return null;
        }
        start++;
        if (start < text.Length && text[start] == '=')
        {
            start++;
        }
        int end = text.Length;
        while (end > start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }
        if (end > start && text[end - 1] == '}')
        {
            end--;
        }
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }
        while (end > start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }
        Step body = new(text[start..end], [.. Enumerable.Range(start, end - start + 1)], [.. Enumerable.Range(start + 1, end - start), end]);
        Step operators = Operators(body.Text);
        Step ternaries = Ternaries(operators.Text);
        Step quoted = Quoted(ternaries.Text);
        Step code = Then(Then(Then(Then(decoded, body), operators), ternaries), quoted);
        // The generator's passes: each read of the prefixes and the holes it parenthesizes reread, until a pass changes nothing.
        for (int pass = 0; pass < PrefixPasses; pass++)
        {
            Step prefixed = Prefixed(code.Text, types ?? new Dictionary<string, string>(), scope);
            Step aliased = Aliased(prefixed.Text);
            if (aliased.Text == code.Text)
            {
                break;
            }
            code = Then(Then(code, prefixed), aliased);
        }
        Step attached = Attached(code.Text);
        code = Then(Then(code, attached), Aliased(attached.Text));
        return new MauiExpressionCode(code.Text, code.From, code.To);
    }

    /// <summary>How many times the generator reads the prefixes at most.</summary>
    private const int PrefixPasses = 4;

    /// <summary>The types a code names by a XAML prefix (<c>local:Helper</c>), outside its strings, but <c>x:</c>'s, as the
    /// generator finds them to resolve.</summary>
    public static IReadOnlyList<string> PrefixedNames(string code)
    {
        bool[] literal = Literals(code);
        List<string> found = [];
        for (int i = 0; i < code.Length; i++)
        {
            if (!literal[i] && PrefixedAt(code, i) is { } length && !NoTypes(code[i..code.IndexOf(':', i)]) && !found.Contains(code.Substring(i, length), StringComparer.Ordinal))
            {
                found.Add(code.Substring(i, length));
            }
        }
        return found;
    }

    /// <summary>Whether a prefix is one the generator never reads a type by: XAML's own <c>x</c>, and C#'s <c>global</c>.</summary>
    private static bool NoTypes(string prefix) => prefix is "x" or "global";

    /// <summary>Where a name being written at a place of the code starts, where MAUI may bind it to the data type: not
    /// after a dot, in a string or past a name's end; null elsewhere, and in code nested too deeply to read.</summary>
    public static int? BoundStart(string code, int at)
    {
        int start = Math.Clamp(at, 0, code.Length);
        while (start > 0 && SyntaxFacts.IsIdentifierPartCharacter(code[start - 1]))
        {
            start--;
        }
        int before = start - 1;
        while (before >= 0 && char.IsWhiteSpace(code[before]))
        {
            before--;
        }
        if ((before >= 0 && code[before] == '.' && before > 0) || CodeBrackets.Expression(code) is not { } parsed || InString(parsed, start))
        {
            return null;
        }
        return start;
    }

    /// <summary>Whether a place of the code is inside a string's text, not an interpolation's hole.</summary>
    private static bool InString(ExpressionSyntax parsed, int at)
    {
        if (at <= 0 || at - 1 >= parsed.FullSpan.End)
        {
            return false;
        }
        SyntaxToken token = parsed.FindToken(at - 1);
        return token.Span.Contains(at - 1) && token.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.InterpolatedStringTextToken or SyntaxKind.CharacterLiteralToken;
    }

    /// <summary>How long a prefixed type's name starting at a place is (<c>local:Helper</c>), not after an ASCII letter, digit
    /// or '_'; null for none. Its prefix and its type's name are read as the generator's pattern reads them: an ASCII
    /// letter or '_' (an upper case letter for the type's) starts each, and a <see cref="Word"/> character carries it on.</summary>
    private static int? PrefixedAt(string code, int at)
    {
        if ((at > 0 && (char.IsAsciiLetterOrDigit(code[at - 1]) || code[at - 1] == '_')) || !StartsName(code[at]))
        {
            return null;
        }
        int colon = NameEnd(code, at);
        if (colon + 1 >= code.Length || code[colon] != ':' || !char.IsAsciiLetterUpper(code[colon + 1]))
        {
            return null;
        }
        return NameEnd(code, colon + 1) - at;
    }

    /// <summary>Each prefixed type's name the code holds, where and how long, found in turn as the generator's pattern finds
    /// them, each read on from the end of the last, strings and all.</summary>
    private static List<(int At, int Length)> PrefixedMatches(string code)
    {
        List<(int At, int Length)> found = [];
        int i = 0;
        while (i < code.Length)
        {
            if (PrefixedAt(code, i) is { } length)
            {
                found.Add((i, length));
                i += length;
                continue;
            }
            i++;
        }
        return found;
    }

    /// <summary>Whether a name in the generator's patterns starts with a character: an ASCII letter or '_'.</summary>
    private static bool StartsName(char c) => char.IsAsciiLetter(c) || c == '_';

    /// <summary>Whether a character carries a name in the generator's patterns on: one .NET's regular expressions read as a
    /// word's (<c>\w</c>), a letter, a non-spacing mark, a decimal digit or connector punctuation.</summary>
    private static bool Word(char c) => CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter
        or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.NonSpacingMark
        or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.ConnectorPunctuation;

    /// <summary>Where the name whose first character stands at a place ends, its <see cref="Word"/> characters read on.</summary>
    private static int NameEnd(string text, int at)
    {
        int end = at + 1;
        while (end < text.Length && Word(text[end]))
        {
            end++;
        }
        return end;
    }

    /// <summary>One of the generator's reads of the code's prefixed types: each a map names written as the map names it in C#,
    /// but where C# reads the code as it stands otherwise (<see cref="ReadOtherwise"/>).</summary>
    private static Step Prefixed(string text, IReadOnlyDictionary<string, string> types, MauiExpressionScope? scope)
    {
        Made made = new();
        int i = 0;
        List<(int At, int Length)> matches = PrefixedMatches(text);
        // Read as C# only where a type would be written.
        if (matches.Any(m => types.ContainsKey(text.Substring(m.At, m.Length))) && Read(text) is { } parsed)
        {
            List<MauiLiteral> literals = LiteralSpans(parsed);
            foreach ((int at, int length) in matches)
            {
                if (!types.TryGetValue(text.Substring(at, length), out string? named) || ReadOtherwise(text, parsed, literals, at, length, named, types, scope))
                {
                    continue;
                }
                for (; i < at; i++)
                {
                    made.Put(text[i], i);
                }
                // The type's own name keeps its place; what stands for the prefix is the prefix's.
                int colon = text.IndexOf(':', at);
                int own = named.LastIndexOf('.') + 1;
                made.Put(named[..own], at, colon + 1 - at);
                for (i = colon + 1; i < at + length; i++)
                {
                    made.Put(text[i], i);
                }
            }
        }
        for (; i < text.Length; i++)
        {
            made.Put(text[i], i);
        }
        return made.Ended(text.Length);
    }

    /// <summary>Whether the generator leaves a prefixed type's name at a place as written, as C# reads the code as it stands:
    /// in a string's text; a prefix of no type, or after a member access's dot; in an interpolation's format, unless the
    /// format starts within the name, a member's name follows it and the prefix names nothing the code reaches; a
    /// conditional's ':' between two names; a tuple's element name, its value's first name one the code reaches; or an
    /// argument's name (<see cref="NamedArgument"/>).</summary>
    private static bool ReadOtherwise(string text, SyntaxNode parsed, List<MauiLiteral> literals, int at, int length, string named,
        IReadOnlyDictionary<string, string> types, MauiExpressionScope? scope)
    {
        if (InLiteral(literals, at, length, out bool format))
        {
            return true;
        }
        int colon = text.IndexOf(':', at);
        string prefix = text[at..colon];
        if (NoTypes(prefix) || MauiCallText.Before(text, at) == '.')
        {
            return true;
        }
        if (format)
        {
            return !literals.Any(l => l.Format && at < l.Start && at + length > l.Start) || !MemberFollows(text, at + length)
                || scope?.HasMember(prefix, methods: false) == true || MauiExpressionNames.Declares(parsed, at, prefix);
        }
        string type = text[(colon + 1)..(at + length)];
        return ConditionalColon(text, parsed, at, length, colon)
            || (TupleLabel(parsed, colon) && Reaches(parsed, colon + 1, type, scope))
            || NamedArgument(text, parsed, literals, at, length, named, types, scope);
    }

    /// <summary>Whether the code reaches a name as the root of an expression at a place: one it declares there, or one the
    /// page's scope has as a member, a namespace or a type.</summary>
    private static bool Reaches(SyntaxNode parsed, int at, string name, MauiExpressionScope? scope) =>
        MauiExpressionNames.Declares(parsed, at, name) || (scope is not null && (scope.HasMember(name, methods: true) || scope.HasNamespaceOrType(name)));

    /// <summary>Whether the generator reads a prefixed type standing as an argument as the argument's name: not where it is
    /// cast to, and where the call is found, only where it has a parameter of the prefix's name; then, for a type the
    /// compilation has, where nothing follows it, or the code reaches the type's name and the type steps through what
    /// follows no better than that name; for one it lacks, where the code reaches the type's name.</summary>
    private static bool NamedArgument(string text, SyntaxNode parsed, List<MauiLiteral> literals, int at, int length, string named,
        IReadOnlyDictionary<string, string> types, MauiExpressionScope? scope)
    {
        if (scope is null || MauiCallText.ArgumentListAt(text, at, literals) is not (int open, bool indexer))
        {
            return false;
        }
        int colon = text.IndexOf(':', at);
        string type = text[(colon + 1)..(at + length)];
        bool member = MemberFollows(text, at + length);
        int after = MauiCallText.Skip(text, at + length);
        if (open == MauiCallText.SkipBack(text, at - 1) && !indexer && after < text.Length && text[after] == ')'
            && MauiCallText.Skip(text, after + 1) is int operand && operand < text.Length && MauiCallText.StartsCastOperand(text[operand])
            && MauiCallText.CalledOn(text, open, true, literals) is null)
        {
            return false;
        }
        bool takes = scope.TakesParameter(text, open, indexer, text[at..colon], literals, types, out bool found);
        if (scope.TypeNamed(named) is { } resolved)
        {
            return takes && (!member || (Reaches(parsed, at, type, scope) && !scope.PrefersPrefixedType(text, parsed, at, colon + 1, literals, resolved)));
        }
        return member ? Reaches(parsed, at, type, scope) && (!found || takes) : (!found || takes) && (!found || Reaches(parsed, at, type, scope));
    }

    private static readonly CSharpParseOptions Script = new(kind: SourceCodeKind.Script);

    /// <summary>A code read as the generator reads it, as a script; null for one nested too deeply for a parser.</summary>
    private static SyntaxNode? Read(string code)
    {
        SyntaxTree tree = CodeBrackets.Parse(SourceText.From(code), Script);
        return CodeBrackets.DeepAt(tree) is null ? tree.GetRoot() : null;
    }

    /// <summary>Where a code's strings' and characters' texts stand, as its tokens have them, each with whether it is an
    /// interpolation's format.</summary>
    private static List<MauiLiteral> LiteralSpans(SyntaxNode parsed)
    {
        List<MauiLiteral> found = [];
        foreach (SyntaxToken token in parsed.DescendantTokens(descendIntoTrivia: true))
        {
            string kind = token.Kind().ToString();
            if (kind.Contains("StringLiteralToken", StringComparison.Ordinal) || kind.Contains("CharacterLiteralToken", StringComparison.Ordinal)
                || kind is "InterpolatedStringTextToken" or "InterpolatedRawStringTextToken")
            {
                found.Add(new MauiLiteral(token.SpanStart, token.Span.End, token.Parent is InterpolationFormatClauseSyntax));
            }
        }
        return found;
    }

    /// <summary>Whether a stretch of code overlaps a string's text other than a format's, and whether it overlaps a format.</summary>
    private static bool InLiteral(List<MauiLiteral> literals, int at, int length, out bool format)
    {
        format = false;
        foreach ((int start, int end, bool isFormat) in literals)
        {
            if (at < end && at + length > start)
            {
                if (!isFormat)
                {
                    format = false;
                    return true;
                }
                format = true;
            }
        }
        return false;
    }

    /// <summary>Whether a member's name follows a place, after white space and generic arguments: a dot, then a letter or '_'.</summary>
    private static bool MemberFollows(string text, int at)
    {
        int i = MauiCallText.Skip(text, at);
        if (i < text.Length && text[i] == '<' && GenericsEnd(text, i, text.Length) is int after)
        {
            i = MauiCallText.Skip(text, after);
        }
        if (i >= text.Length || text[i] != '.')
        {
            return false;
        }
        int member = MauiCallText.Skip(text, i + 1);
        return member < text.Length && (char.IsLetter(text[member]) || text[member] == '_');
    }

    /// <summary>Whether a prefixed type's ':' is a conditional's that C# would lose without the name before it: the code with
    /// the name taken for one name leaves that conditional with no ':'.</summary>
    private static bool ConditionalColon(string text, SyntaxNode parsed, int at, int length, int colon)
    {
        if (TokenAt(parsed, colon) is not { Parent: ConditionalExpressionSyntax }
            || Read(text[..at] + "__x" + text[(at + length)..]) is not { FullSpan.Length: > 0 } read)
        {
            return false;
        }
        SyntaxToken near = read.FindToken(Math.Min(at, read.FullSpan.End - 1));
        return near.Parent?.AncestorsAndSelf().OfType<ConditionalExpressionSyntax>().FirstOrDefault() is { } conditional && conditional.ColonToken.IsMissing;
    }

    /// <summary>Whether a prefixed type's ':' names a tuple's element.</summary>
    private static bool TupleLabel(SyntaxNode parsed, int colon) =>
        TokenAt(parsed, colon) is { Parent: NameColonSyntax { Parent: ArgumentSyntax { Parent: TupleExpressionSyntax } } };

    /// <summary>The ':' token starting at a place; null where none does.</summary>
    private static SyntaxToken? TokenAt(SyntaxNode parsed, int colon)
    {
        if (colon >= parsed.FullSpan.End)
        {
            return null;
        }
        SyntaxToken token = parsed.FindToken(colon);
        return token.IsKind(SyntaxKind.ColonToken) && token.SpanStart == colon ? token : null;
    }

    /// <summary>Each attached property read from an element (<c>label.(Grid.Row)</c>) as its getter's call
    /// (<c>Grid.GetRow(label)</c>), outside strings.</summary>
    private static Step Attached(string text)
    {
        Made made = new();
        bool[] literal = Literals(text);
        int i = 0;
        while (i < text.Length)
        {
            if (!literal[i] && AttachedAt(text, i) is { } read)
            {
                for (int k = read.Type; k < read.Dot; k++)
                {
                    made.Put(text[k], k);
                }
                made.Put(".Get", read.Dot, 1);
                for (int k = read.Dot + 1; k < read.Close; k++)
                {
                    made.Put(text[k], k);
                }
                made.Put('(', read.Open);
                for (int k = i; k < read.Open - 1; k++)
                {
                    made.Put(text[k], k);
                }
                made.Put(')', read.Close);
                i = read.Close + 1;
                continue;
            }
            made.Put(text[i], i);
            i++;
        }
        return made.Ended(text.Length);
    }

    /// <summary>An attached property read from an element starting at a place, not after a <see cref="Word"/> character or a
    /// dot: where its type's name starts, the dot before the property's, and its parentheses; null for none. Its names are
    /// read as the generator's pattern reads them (<see cref="PrefixedAt"/>), and the property's as a name of letters, digits
    /// and '_' alone, as the generator splits one off.</summary>
    private static (int Type, int Dot, int Open, int Close)? AttachedAt(string text, int at)
    {
        if ((at > 0 && (Word(text[at - 1]) || text[at - 1] == '.')) || !StartsName(text[at]))
        {
            return null;
        }
        int end = NameEnd(text, at);
        if (end + 2 >= text.Length || text[end] != '.' || text[end + 1] != '(')
        {
            return null;
        }
        int open = end + 1;
        int type = open + 1;
        int i = text.AsSpan(type).StartsWith("global::") ? type + "global::".Length : type;
        int dot = -1;
        while (true)
        {
            if (i >= text.Length || !StartsName(text[i]))
            {
                return null;
            }
            int name = i;
            i = NameEnd(text, i);
            if (i >= text.Length)
            {
                return null;
            }
            if (text[i] == ')')
            {
                return dot > 0 && Plain(text.AsSpan(name, i - name)) ? (type, dot, open, i) : null;
            }
            if (text[i] != '.')
            {
                return null;
            }
            dot = i;
            i++;
        }
    }

    /// <summary>Whether a name is of letters, digits and '_' alone.</summary>
    private static bool Plain(ReadOnlySpan<char> name)
    {
        foreach (char c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Which characters of a code are a string's or a character's text, not code: an interpolation's holes are code.</summary>
    private static bool[] Literals(string code)
    {
        bool[] literal = new bool[code.Length];
        int i = 0;
        while (i < code.Length)
        {
            if (code[i] is '"' or '\'')
            {
                bool interpolated = i > 0 && (code[i - 1] == '$' || (code[i - 1] == '@' && i > 1 && code[i - 2] == '$'));
                i = Literal(code, i, interpolated, literal);
                continue;
            }
            i++;
        }
        return literal;
    }

    /// <summary>Marks a string opened at a place as text, its holes left code, and says where it ends.</summary>
    private static int Literal(string code, int open, bool interpolated, bool[] literal)
    {
        char quote = code[open];
        literal[open] = true;
        int i = open + 1;
        while (i < code.Length)
        {
            if (code[i] == '\\' && i + 1 < code.Length)
            {
                literal[i] = literal[i + 1] = true;
                i += 2;
                continue;
            }
            if (interpolated && code[i] == '{' && !(i + 1 < code.Length && code[i + 1] == '{'))
            {
                literal[i] = true;
                int end = HoleEnd(code, i + 1, code.Length);
                if (end < code.Length)
                {
                    literal[end] = true;
                }
                i = end + 1;
                continue;
            }
            literal[i] = true;
            if (code[i] == quote)
            {
                return i + 1;
            }
            i++;
        }
        return i;
    }

    /// <summary>A step's text, and for each of its characters, and its end, where what it stands for starts and ends in the
    /// text before it.</summary>
    private sealed record Step(string Text, int[] From, int[] To);

    /// <summary>The second step's text placed in what the first came from.</summary>
    private static Step Then(Step first, Step second)
    {
        int last = first.From.Length - 1;
        int[] from = new int[second.From.Length];
        int[] to = new int[second.From.Length];
        for (int i = 0; i < from.Length; i++)
        {
            int start = Math.Clamp(second.From[i], 0, last);
            from[i] = first.From[start];
            to[i] = from[i];
            for (int k = start; k < Math.Min(second.To[i], last); k++)
            {
                to[i] = Math.Max(to[i], first.To[k]);
            }
        }
        return new Step(second.Text, from, to);
    }

    /// <summary>A text being made, each character with where what it stands for starts and ends in the text before.</summary>
    private sealed class Made
    {
        private readonly System.Text.StringBuilder text = new();
        private readonly List<int> from = [];
        private readonly List<int> to = [];

        /// <summary>Text standing for the <paramref name="length"/> characters at <paramref name="at"/>.</summary>
        public void Put(string put, int at, int length)
        {
            text.Append(put);
            for (int i = 0; i < put.Length; i++)
            {
                from.Add(at);
                to.Add(at + length);
            }
        }

        public void Put(char put, int at)
        {
            text.Append(put);
            from.Add(at);
            to.Add(at + 1);
        }

        /// <summary>A character standing for nothing written, placed at <paramref name="at"/>.</summary>
        public void Inserted(char put, int at)
        {
            text.Append(put);
            from.Add(at);
            to.Add(at);
        }

        public Step Ended(int end) => new(text.ToString(), [.. from, end], [.. to, end]);
    }

    /// <summary>The value with its character references read.</summary>
    private static Step Decoded(string raw)
    {
        Made made = new();
        int i = 0;
        while (i < raw.Length)
        {
            if (raw[i] == '&' && XmlEntities.ReferenceAt(raw, i, out int length) is { } named)
            {
                made.Put(named, i, length);
                i += length;
                continue;
            }
            made.Put(raw[i], i);
            i++;
        }
        return made.Ended(raw.Length);
    }

    /// <summary>The operator words between spaces as C#'s operators, outside strings.</summary>
    private static Step Operators(string text)
    {
        Made made = new();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c is '"' or '\'')
            {
                (int close, _) = Closing(text, i, text.Length, c);
                for (int k = i; k < close; k++)
                {
                    made.Put(text[k], k);
                }
                i = close;
                continue;
            }
            if (i > 0 && text[i - 1] == ' ' && WordAt(text, i) is { } word)
            {
                made.Put(word.Operator, i, word.Word.Length);
                i += word.Word.Length;
                continue;
            }
            made.Put(c, i);
            i++;
        }
        return made.Ended(text.Length);
    }

    /// <summary>The operator word at a place after a space, followed by one; null for none.</summary>
    private static (string Word, string Operator)? WordAt(string text, int at)
    {
        foreach ((string Word, string Operator) word in Words)
        {
            int after = at + word.Word.Length;
            if (after < text.Length && text[after] == ' ' && string.Compare(text, at, word.Word, 0, word.Word.Length, StringComparison.OrdinalIgnoreCase) == 0)
            {
                return word;
            }
        }
        return null;
    }

    /// <summary>Each interpolation's hole whose expression is a conditional at its top put in parentheses, which C# would
    /// otherwise read the conditional's ':' in as a format's start.</summary>
    private static Step Ternaries(string text) => Holes(text, (code, first, last) => TopConditional(code, first, last) ? last : null);

    /// <summary>Each interpolation's hole whose code names an alias's member at its top (<c>global::App.Helper.Name</c>) put in
    /// parentheses up to its alignment or format, which C# would otherwise read the alias's "::" in as a format's start.</summary>
    private static Step Aliased(string text) => text.Contains('$', StringComparison.Ordinal) && text.Contains("::", StringComparison.Ordinal)
        ? Holes(text, AliasedEnd)
        : new(text, [.. Enumerable.Range(0, text.Length + 1)], [.. Enumerable.Range(1, text.Length), text.Length]);

    /// <summary>The text with each interpolation's hole put in parentheses from its code's first character up to where
    /// <paramref name="wrapped"/> says, given the hole's code trimmed; left as it is where that says null.</summary>
    private static Step Holes(string text, Func<string, int, int, int?> wrapped)
    {
        Made made = new();
        Interpolations(text, 0, text.Length, made, wrapped);
        return made.Ended(text.Length);
    }

    private static void Interpolations(string text, int from, int to, Made made, Func<string, int, int, int?> wrapped)
    {
        int i = from;
        while (i < to)
        {
            char c = text[i];
            if (c == '$' && i + 1 < to && text[i + 1] is '\'' or '"')
            {
                char delimiter = text[i + 1];
                made.Put(c, i);
                made.Put(delimiter, i + 1);
                i += 2;
                while (i < to)
                {
                    char at = text[i];
                    if (at == '\\' && i + 1 < to)
                    {
                        made.Put(at, i);
                        made.Put(text[i + 1], i + 1);
                        i += 2;
                        continue;
                    }
                    if (at == delimiter)
                    {
                        made.Put(at, i);
                        i++;
                        break;
                    }
                    if ((at == '{' || at == '}') && i + 1 < to && text[i + 1] == at)
                    {
                        made.Put(at, i);
                        made.Put(at, i + 1);
                        i += 2;
                        continue;
                    }
                    if (at == '{')
                    {
                        int hole = i + 1;
                        int end = HoleEnd(text, hole, to);
                        made.Put('{', i);
                        Hole(text, hole, end, made, wrapped);
                        if (end < to && text[end] == '}')
                        {
                            made.Put('}', end);
                            i = end + 1;
                        }
                        else
                        {
                            i = end;
                        }
                        continue;
                    }
                    made.Put(at, i);
                    i++;
                }
                continue;
            }
            if (c is '\'' or '"')
            {
                (int close, _) = Closing(text, i, to, c);
                for (int k = i; k < close; k++)
                {
                    made.Put(text[k], k);
                }
                i = close;
                continue;
            }
            made.Put(c, i);
            i++;
        }
    }

    /// <summary>A hole's expression, its own interpolations read in turn, in parentheses up to where <paramref name="wrapped"/>
    /// says.</summary>
    private static void Hole(string text, int from, int to, Made made, Func<string, int, int, int?> wrapped)
    {
        int first = from;
        while (first < to && char.IsWhiteSpace(text[first]))
        {
            first++;
        }
        int last = to;
        while (last > first && char.IsWhiteSpace(text[last - 1]))
        {
            last--;
        }
        int? closed = wrapped(text, first, last);
        for (int k = from; k < first; k++)
        {
            made.Put(text[k], k);
        }
        if (closed is int end)
        {
            made.Inserted('(', first);
            Interpolations(text, first, end, made, wrapped);
            made.Inserted(')', end);
            Interpolations(text, end, last, made, wrapped);
        }
        else
        {
            Interpolations(text, first, last, made, wrapped);
        }
        for (int k = last; k < to; k++)
        {
            made.Put(text[k], k);
        }
    }

    /// <summary>Where the parentheses close around a hole's code that names an alias's member ("::") outside its brackets and
    /// strings before its alignment or format: before that clause and the white space ahead of it, else at the code's end;
    /// null for a hole that names none there.</summary>
    private static int? AliasedEnd(string text, int first, int last)
    {
        int clause = ClauseStart(text, first, last);
        if (AtTop(text, first, clause, i => text[i] == ':' && i + 1 < clause && text[i + 1] == ':' ? null : i + 1) is null)
        {
            return null;
        }
        while (clause > first && char.IsWhiteSpace(text[clause - 1]))
        {
            clause--;
        }
        return clause;
    }

    /// <summary>Where a hole's alignment or format starts, the hole's code ending at <paramref name="last"/>: as C# reads the
    /// hole with each alias's "::" read as no format's start, else, where C# can't read it whole, the first ',' or lone ':'
    /// outside its brackets, strings and generic arguments; <paramref name="last"/> for a hole with neither.</summary>
    private static int ClauseStart(string text, int first, int last)
    {
        string masked = Masked(text, first, last);
        string fence = new('"', Math.Max(3, LongestRun(masked, '"') + 1));
        string opened = "$" + fence + "\n{";
        if (CodeBrackets.Expression(opened + masked + "}\n" + fence)?.DescendantNodes().OfType<InterpolationSyntax>()
                .FirstOrDefault(h => h.OpenBraceToken.Span.End == opened.Length) is { ContainsDiagnostics: false } read
            && !read.CloseBraceToken.IsMissing && read.CloseBraceToken.SpanStart == opened.Length + masked.Length)
        {
            return (read.AlignmentClause?.SpanStart ?? read.FormatClause?.SpanStart) is int clause ? first + clause - opened.Length : last;
        }
        return AtTop(text, first, last, i => text[i] switch
        {
            '<' when GenericsEnd(text, i, last) is int after => after,
            ':' when i + 1 < last && text[i + 1] == ':' => i + 2,
            ':' or ',' => null,
            _ => i + 1,
        }) ?? last;
    }

    /// <summary>Code with each alias's "::" outside its strings written as ". ", which C# reads as no format's start, its
    /// length kept.</summary>
    private static string Masked(string text, int from, int to)
    {
        char[] masked = text[from..to].ToCharArray();
        int i = from;
        while (i < to)
        {
            if (Skipped(text, ref i, to))
            {
                continue;
            }
            if (text[i] == ':' && i + 1 < to && text[i + 1] == ':')
            {
                (masked[i - from], masked[i + 1 - from]) = ('.', ' ');
                i += 2;
                continue;
            }
            i++;
        }
        return new string(masked);
    }

    /// <summary>The most of one character a text holds in a row.</summary>
    private static int LongestRun(string text, char of)
    {
        int longest = 0;
        int run = 0;
        foreach (char c in text)
        {
            run = c == of ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        return longest;
    }

    /// <summary>Just past generic arguments opened at <paramref name="at"/> (<c>&lt;int, string&gt;</c>), read as the
    /// generator tells them from a comparison: names, dots, commas and the like alone up to the '&gt;' that closes them, a
    /// bracket, a dot, a comma, a ':' or the code's end after it; null where it reads none.</summary>
    private static int? GenericsEnd(string text, int at, int to)
    {
        if (at + 1 < to && text[at + 1] is '<' or '=')
        {
            return null;
        }
        int angles = 0;
        int parentheses = 0;
        int brackets = 0;
        for (int i = at; i < to; i++)
        {
            char c = text[i];
            if (c == '(')
            {
                parentheses++;
            }
            else if (c == '[')
            {
                brackets++;
            }
            else if (c == ')' && parentheses-- == 0)
            {
                return null;
            }
            else if (c == ']' && brackets-- == 0)
            {
                return null;
            }
            else if (c is ')' or ']' || parentheses > 0 || brackets > 0)
            {
                continue;
            }
            else if (c == '<')
            {
                angles++;
            }
            else if (c == '>')
            {
                angles--;
                if (angles == 0)
                {
                    int next = i + 1;
                    while (next < to && char.IsWhiteSpace(text[next]))
                    {
                        next++;
                    }
                    return next >= to || text[next] is '(' or '.' or '[' or ',' or ':' or ')' or ']' or '}' ? i + 1 : null;
                }
            }
            else if (!char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c) && c is not ('_' or '.' or ',' or ':' or '?' or '*'))
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>The first place of code outside its brackets and strings where <paramref name="step"/> stops, else null:
    /// given each such place in turn, it says where to read on from, or null to stop there.</summary>
    private static int? AtTop(string text, int from, int to, Func<int, int?> step)
    {
        int depth = 0;
        int i = from;
        while (i < to)
        {
            if (Skipped(text, ref i, to))
            {
                continue;
            }
            char c = text[i];
            if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (depth == 0)
            {
                if (step(i) is not int next)
                {
                    return i;
                }
                i = next;
                continue;
            }
            i++;
        }
        return null;
    }

    /// <summary>Moves past an escaped character or a string at <paramref name="i"/>, whether there was one.</summary>
    private static bool Skipped(string text, ref int i, int to)
    {
        char c = text[i];
        if (c == '\\' && i + 1 < to)
        {
            i += 2;
            return true;
        }
        if (c is '\'' or '"')
        {
            i = Closing(text, i, to, c).After;
            return true;
        }
        return false;
    }

    /// <summary>Where a hole opened at <paramref name="from"/> ends: its closing brace, past nested ones and strings.</summary>
    private static int HoleEnd(string text, int from, int to)
    {
        int depth = 1;
        int i = from;
        while (i < to)
        {
            if (Skipped(text, ref i, to))
            {
                continue;
            }
            char c = text[i];
            if (c == '{')
            {
                depth++;
            }
            else if (c == '}' && --depth == 0)
            {
                return i;
            }
            i++;
        }
        return to;
    }

    /// <summary>Whether an expression holds a conditional's '?' outside its brackets and strings (not '??', '?.' or '?[').</summary>
    private static bool TopConditional(string text, int from, int to) =>
        AtTop(text, from, to, i => text[i] != '?' ? i + 1 : (i + 1 < to ? text[i + 1] : '\0') switch
        {
            '?' => i + 2,
            '.' or '[' => i + 1,
            _ => null,
        }) is not null;

    /// <summary>Each single-quoted string as a double-quoted one: an escaped single quote unescaped, a bare double quote
    /// escaped, every other escape kept; an unclosed one left as it stands, as the generator leaves it.</summary>
    private static Step Quoted(string text)
    {
        Made made = new();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '"')
            {
                (int after, _) = Closing(text, i, text.Length, '"');
                for (int k = i; k < after; k++)
                {
                    made.Put(text[k], k);
                }
                i = after;
                continue;
            }
            if (c != '\'')
            {
                made.Put(c, i);
                i++;
                continue;
            }
            (int close, bool closed) = Closing(text, i, text.Length, '\'');
            if (!closed)
            {
                for (int k = i; k < close; k++)
                {
                    made.Put(text[k], k);
                }
                i = close;
                continue;
            }
            made.Put('"', i);
            int at = i + 1;
            while (at < close - 1)
            {
                if (text[at] == '\\' && at + 1 < close - 1)
                {
                    made.Put(text[at + 1] == '\'' ? "'" : text.Substring(at, 2), at, 2);
                    at += 2;
                    continue;
                }
                made.Put(text[at] == '"' ? "\\\"" : text[at].ToString(), at, 1);
                at++;
            }
            made.Put('"', close - 1);
            i = close;
        }
        return made.Ended(text.Length);
    }

    /// <summary>Just past the quote that closes a string opened at <paramref name="open"/>, its escapes passed over, and
    /// whether one closes it; the end where none does.</summary>
    private static (int After, bool Closed) Closing(string text, int open, int end, char quote)
    {
        int i = open + 1;
        while (i < end)
        {
            if (text[i] == '\\' && i + 1 < end)
            {
                i += 2;
                continue;
            }
            if (text[i] == quote)
            {
                return (i + 1, true);
            }
            i++;
        }
        return (end, false);
    }
}
