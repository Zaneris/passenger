using System.Runtime.InteropServices;

namespace Passenger.Workspace;

public static partial class CssRules
{
    /// <summary>The most names a rule's <c>&amp;</c> is taken for, and the longest one made of it: lists nested in lists
    /// multiply, and names made of names grow with each level.</summary>
    private const int MostParents = 64;
    private const int LongestMade = 200;

    /// <summary>How many characters of names made of a <c>&amp;</c> a read makes for each of its text's, beyond one level's
    /// most: past them, a name made there is told only by how it ends, so a stylesheet of long lists does not fill the memory.</summary>
    private const int MadePerCharacter = 4;

    /// <summary>A block that holds rules: whether they are past a <c>::deep</c>, the names its selectors end with, which a
    /// <c>&amp;</c> in it stands for, and which of the rules found are its own, whose declarations end where it does.</summary>
    private readonly record struct Block(bool Deep, IReadOnlyList<(string Name, bool Id)> Ends, int Rules = 0, int RulesEnd = 0);

    /// <summary>One pass over a stylesheet: the blocks open are kept in a stack of its own, a rule's end told it as its block
    /// closes, and each interpolation looked at is remembered, so no depth ends it and nothing is looked for twice.</summary>
    private sealed class Reader(string css, StyleSyntax syntax, StyleReading reading)
    {
        private static readonly Block Root = new(false, []);

        private readonly List<CssClassRule> rules = [];
        private readonly List<StyleName> names = [];
        private readonly List<StyleGuess> guesses = [];
        private readonly List<string> imports = [];

        /// <summary>The blocks open that hold rules, a rule's own too: deeper, a block is no rule's.</summary>
        private readonly Stack<Block> ruling = new();

        /// <summary>Where each interpolation looked at ends, past its '}', by where it begins; -1 for one that ends nowhere.</summary>
        private readonly Dictionary<int, int> interpolations = [];

        /// <summary>What begins one, before its '{'; none in CSS.</summary>
        private readonly char interpolating = syntax switch { StyleSyntax.Scss => '#', StyleSyntax.Less => '@', _ => '\0' };

        /// <summary>The characters of names made of a <c>&amp;</c> still to be made.</summary>
        private long making = (long)css.Length * MadePerCharacter + MostParents * LongestMade;

        public StyleNaming Naming => new(names, guesses);

        public CssSheet Read()
        {
            int i = 0;
            int depth = 0;
            int start = 0;
            // Whether anything but white space and comments was read since: a comment before a rule is no part of its selector.
            bool begun = false;
            while (i < css.Length)
            {
                int from = i;
                char c = css[i];
                if (Comment(i, css.Length) is { } past)
                {
                    i = past;
                    start = begun ? start : i;
                    continue;
                }
                begun |= !char.IsWhiteSpace(c);
                if (c is '"' or '\'')
                {
                    i = StringEnd(i, css.Length);
                }
                else if (c == '\\')
                {
                    i += 2;
                }
                else if (c == '(' && UnquotedUrl(css, i))
                {
                    int end = css.IndexOf(')', i);
                    i = end < 0 ? css.Length : end + 1;
                }
                else if (Interpolated(i, css.Length) is { } interpolated)
                {
                    i = interpolated;
                }
                else if (c == '{')
                {
                    if (depth == ruling.Count && Opened(start, i, ruling.TryPeek(out Block outer) ? outer : Root) is { } block)
                    {
                        ruling.Push(block);
                    }
                    depth++;
                    start = ++i;
                    begun = false;
                }
                else if (c == '}')
                {
                    if (depth == ruling.Count)
                    {
                        Statement(start, i);
                    }
                    depth = Math.Max(0, depth - 1);
                    if (depth < ruling.Count)
                    {
                        Ended(ruling.Pop(), i);
                    }
                    start = ++i;
                    begun = false;
                }
                else if (c == ';' && depth == ruling.Count)
                {
                    Statement(start, i);
                    if (depth == 0 && Import(css.AsSpan(start, i - start)) is { } imported)
                    {
                        imports.Add(imported);
                    }
                    start = ++i;
                    begun = false;
                }
                else
                {
                    i++;
                }
                reading.Over(i - from);
            }
            // The text's end closes a statement as its ';' does.
            if (depth == 0 && Import(css.AsSpan(Math.Min(start, css.Length))) is { } last)
            {
                imports.Add(last);
            }
            return new CssSheet(css, rules, imports, Naming);
        }

        /// <summary>A rule's block ends, its '}' at a place: there end its declarations.</summary>
        private void Ended(Block block, int at)
        {
            foreach (ref CssClassRule rule in CollectionsMarshal.AsSpan(rules)[block.Rules..block.RulesEnd])
            {
                rule = rule with { BodyEnd = at };
            }
        }

        /// <summary>The block a '{' opens after what is written from <paramref name="start"/>, where it holds rules; null for
        /// one passed over.</summary>
        private Block? Opened(int start, int brace, Block outer)
        {
            ReadOnlySpan<char> written = css.AsSpan(start, brace - start);
            ReadOnlySpan<char> head = written.Trim();
            int at = start + written.Length - written.TrimStart().Length;
            reading.Over(written.Length);
            if (head.Length > 0 && head[0] == '@')
            {
                string name = AtName(head[1..]);
                bool holds = syntax == StyleSyntax.Css ? Grouping.Contains(name) : !Holding.Contains(name);
                if (holds && Selecting.Contains(name))
                {
                    Block within = Selector(at + 1 + name.Length, brace, outer, at);
                    // What a scope's own selectors name is no parent of a '&' in it, as a rule's at the root is.
                    return name.Equals("scope", StringComparison.OrdinalIgnoreCase) ? within with { Deep = outer.Deep, Ends = outer.Ends } : within;
                }
                return holds ? outer with { Rules = 0, RulesEnd = 0 } : null;
            }
            // SCSS's nested properties (font: { family: … }) hold declarations, and a custom property's block is its value.
            return CustomProperty(head) || (syntax != StyleSyntax.Css && head.EndsWith(":")) ? null : Selector(at, brace, outer, at);
        }

        /// <summary>What a statement names: SCSS's <c>@extend</c>, Less's <c>:extend(…)</c> and calls of a mixin, a class's rule.</summary>
        private void Statement(int start, int end)
        {
            if (syntax == StyleSyntax.Css)
            {
                return;
            }
            ReadOnlySpan<char> text = css.AsSpan(start, end - start);
            int from = start + text.Length - text.TrimStart().Length;
            ReadOnlySpan<char> written = css.AsSpan(from, end - from);
            reading.Over(text.Length);
            if (syntax == StyleSyntax.Scss && written.StartsWith("@extend", StringComparison.OrdinalIgnoreCase))
            {
                Selector(from + "@extend".Length, end, Root, null);
            }
            else if (syntax == StyleSyntax.Less && written.IndexOf(":extend(", StringComparison.OrdinalIgnoreCase) is int extended and >= 0)
            {
                Selector(from + extended, end, Root, null);
            }
            else if (syntax == StyleSyntax.Less && written.Length > 0 && written[0] is '.' or '#')
            {
                int call = written.IndexOf('(');
                Selector(from, call < 0 ? end : from + call, Root, null);
            }
        }

        /// <summary>Past an interpolation that begins at a place (SCSS's <c>#{…}</c>, Less's <c>@{…}</c>); null where none does.</summary>
        private int? Interpolated(int at, int limit)
        {
            if (interpolating == '\0' || at + 1 >= limit || css[at] != interpolating || css[at + 1] != '{')
            {
                return null;
            }
            if (!interpolations.TryGetValue(at, out int past))
            {
                past = Interpolation(at);
            }
            return past < 0 ? null : Math.Min(past, limit);
        }

        /// <summary>Where an interpolation ends, those in it kept too: none holds a declaration's end or another's block.</summary>
        private int Interpolation(int at)
        {
            Stack<int> opened = new([at]);
            int i = at + 2;
            while (i < css.Length && opened.Count > 0 && css[i] is var c and not ';')
            {
                if (c is '"' or '\'')
                {
                    i = StringEnd(i, css.Length);
                }
                else if (c == '}')
                {
                    interpolations[opened.Pop()] = ++i;
                }
                else if (c == interpolating && i + 1 < css.Length && css[i + 1] == '{')
                {
                    opened.Push(i);
                    i += 2;
                }
                else if (c == '{')
                {
                    break;
                }
                else
                {
                    i += c == '\\' ? 2 : 1;
                }
            }
            foreach (int left in opened)
            {
                interpolations[left] = -1;
            }
            reading.Over(i - at);
            return interpolations[at];
        }

        /// <summary>The classes and ids a selector from <paramref name="start"/> to its end names, each class once per rule where
        /// it is one (<paramref name="rule"/>: where that begins), those of a rule nested past a ::deep all deep; and the block
        /// it opens.</summary>
        public Block Selector(int start, int end, Block outer, int? rule)
        {
            int from = start;
            while (from < end && char.IsWhiteSpace(css[from]))
            {
                from++;
            }
            int first = rules.Count;
            HashSet<string>? named = null;
            // Past a ::deep in this selector of the list: each ',' begins another.
            bool deep = outer.Deep;
            bool holdsDeep = outer.Deep;
            List<(string Name, bool Id)> ends = [];
            // The names the selector read so far ends with, where the last one read is at its end.
            IReadOnlyList<(string Name, bool Id)> last = [];
            int lastEnd = -1;
            int round = 0;
            int i = from;
            while (i < end)
            {
                char c = css[i];
                if (Interpolated(i, end) is { } past)
                {
                    // A name goes on from what the interpolation gives (#{&}-title).
                    int rest = Run(css, past, end);
                    if (rest > past)
                    {
                        guesses.Add(new StyleGuess(string.Empty, css[past..rest], i, rest - i));
                    }
                    i = rest;
                }
                else if (c == ',')
                {
                    if (round == 0)
                    {
                        End(i);
                    }
                    deep = outer.Deep;
                    i++;
                }
                else if (c == ':' && css.AsSpan(i, end - i).StartsWith("::deep", StringComparison.OrdinalIgnoreCase))
                {
                    deep = true;
                    holdsDeep = true;
                    i += 6;
                }
                else if (c is '"' or '\'')
                {
                    i = StringEnd(i, end);
                }
                else if (Comment(i, end) is { } commented)
                {
                    i = commented;
                }
                else if (c == '[')
                {
                    i = Attribute(i, end, name => Rule(name.Name, name.Start));
                }
                else if (c == '\\')
                {
                    i += 2;
                }
                else if (c == '&' && syntax != StyleSyntax.Css)
                {
                    lastEnd = i = Parents(i);
                }
                else if (c is '.' or '#')
                {
                    (string name, int after) = Name(css, i + 1, end);
                    if (Interpolated(after, end) is not null && (name.Length > 0 || after == i + 1))
                    {
                        i = Put(name, i, after, c == '#');
                        continue;
                    }
                    if (name.Length > 0)
                    {
                        names.Add(new StyleName(name, c == '#', i + 1, after - i - 1));
                        last = [(name, c == '#')];
                        lastEnd = after;
                        if (c == '.')
                        {
                            Rule(name, i + 1);
                        }
                    }
                    i = Math.Max(after, i + 1);
                }
                else
                {
                    round += c == '(' ? 1 : c == ')' ? -1 : 0;
                    i++;
                }
            }
            End(end);
            reading.Over(end - start);
            return new Block(holdsDeep, ends, first, rules.Count);

            void Rule(string name, int at)
            {
                if (rule is { } of && (named ??= new HashSet<string>(StringComparer.Ordinal)).Add(name))
                {
                    // Its block ends with the text until it is seen to close.
                    rules.Add(new CssClassRule(name, at, of, end + 1, css.Length, deep));
                }
            }

            // A selector of the list ends: what a '&' under it stands for, where a name ends it.
            void End(int at)
            {
                while (at > from && char.IsWhiteSpace(css[at - 1]))
                {
                    at--;
                }
                if (at == lastEnd && ends.Count < MostParents)
                {
                    ends.AddRange(last.Take(MostParents - ends.Count));
                }
                (last, lastEnd) = ([], -1);
            }

            // A '&' and what is written on to it (&-title): past it, each name made of one it stands for a guess.
            int Parents(int at)
            {
                int suffix = Run(css, at + 1, end);
                if (suffix == at + 1)
                {
                    last = outer.Ends;
                    return suffix;
                }
                bool open = Interpolated(suffix, end) is not null;
                string written = css[(at + 1)..suffix];
                List<(string Name, bool Id)> made = [];
                foreach ((string parent, bool id) in outer.Ends.Where(p => p.Name.Length + written.Length <= LongestMade))
                {
                    if ((making -= parent.Length + written.Length) < 0)
                    {
                        guesses.Add(new StyleGuess(string.Empty, written, at, suffix - at));
                        made.Clear();
                        break;
                    }
                    string name = parent + written;
                    made.Add((name, id));
                    guesses.Add(new StyleGuess(name, string.Empty, at, suffix - at, open ? null : parent, id));
                }
                last = open ? [] : made;
                return suffix;
            }

            // A name with interpolation in it: what it begins with, and what it ends with after the last.
            int Put(string begins, int mark, int at, bool id)
            {
                int rest = at;
                while (Interpolated(at, end) is { } past)
                {
                    rest = past;
                    at = Run(css, past, end);
                }
                if (begins.Length + at - rest > 0)
                {
                    guesses.Add(new StyleGuess(begins, css[rest..at], mark, at - mark, Id: id));
                }
                return at;
            }
        }

        /// <summary>Past an attribute selector from its '[': a class's or an id's given whole (<c>[class~="a"]</c>,
        /// <c>[class="a b"]</c>, <c>[id=a]</c>) is named, each class told to <paramref name="classNamed"/>, and one given in part
        /// (<c>[class^="icon-"]</c>) a guess.</summary>
        private int Attribute(int open, int limit, Action<StyleName> classNamed)
        {
            int i = open + 1;
            int close = i;
            while (close < limit && css[close] != ']')
            {
                close = css[close] is '"' or '\'' ? StringEnd(close, limit) : close + 1;
            }
            reading.Over(close - open);
            int equals = css.IndexOf('=', i, close - i);
            if (equals < 0)
            {
                return Math.Min(close + 1, limit);
            }
            bool whole = css[equals - 1] is not ('^' or '$' or '*' or '|' or '~');
            char match = whole ? '=' : css[equals - 1];
            ReadOnlySpan<char> attribute = css.AsSpan(i, (whole ? equals : equals - 1) - i).Trim();
            bool id = attribute.Equals("id", StringComparison.OrdinalIgnoreCase);
            int from = equals + 1;
            while (from < close && char.IsWhiteSpace(css[from]))
            {
                from++;
            }
            bool quoted = from < close && css[from] is '"' or '\'';
            int to = quoted ? Math.Max(from + 1, Math.Min(StringEnd(from, limit) - 1, close)) : Run(css, from, close);
            from += quoted ? 1 : 0;
            ReadOnlySpan<char> value = css.AsSpan(from, to - from);
            // An escape in a string is the string's own: a name with one is left to a person.
            if ((!id && !attribute.Equals("class", StringComparison.OrdinalIgnoreCase)) || value.IsWhiteSpace() || value.Contains('\\') || value.Contains('{'))
            {
                return Math.Min(close + 1, limit);
            }
            if (match is '=' or '~')
            {
                for (int at = from; at < to; at++)
                {
                    int word = at;
                    while (at < to && !char.IsWhiteSpace(css[at]))
                    {
                        at++;
                    }
                    if (at > word)
                    {
                        StyleName name = new(css[word..at], id, word, at - word, quoted ? StyleWriting.Plain : StyleWriting.Selector);
                        names.Add(name);
                        if (!id)
                        {
                            classNamed(name);
                        }
                    }
                }
            }
            else
            {
                string part = value.Trim().ToString();
                guesses.Add(match == '$' ? new StyleGuess(string.Empty, part, from, to - from, Id: id) : new StyleGuess(part, string.Empty, from, to - from, Id: id));
            }
            return Math.Min(close + 1, limit);
        }

        /// <summary>Past a comment that begins at a place, SCSS's and Less's to the line's end too; null where none does.</summary>
        private int? Comment(int at, int limit)
        {
            if (css[at] != '/' || at + 1 >= limit || !(css[at + 1] == '*' || (css[at + 1] == '/' && syntax != StyleSyntax.Css)))
            {
                return null;
            }
            int end = css[at + 1] == '*' ? css.IndexOf("*/", at + 2, limit - at - 2, StringComparison.Ordinal) : css.AsSpan(at, limit - at).IndexOfAny('\n', '\r');
            int past = end < 0 ? limit : css[at + 1] == '*' ? end + 2 : at + end;
            reading.Over(past - at);
            return past;
        }

        /// <summary>Where a quoted string that opens at <paramref name="at"/> ends: past its closing quote, or at the end of its
        /// line where it has none.</summary>
        private int StringEnd(int at, int limit)
        {
            char quote = css[at];
            int i = at + 1;
            while (i < limit && css[i] != quote && css[i] != '\n')
            {
                i += css[i] == '\\' ? 2 : 1;
            }
            int end = Math.Min(i + 1, limit);
            reading.Over(end - at);
            return end;
        }
    }
}
