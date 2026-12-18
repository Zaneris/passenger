using System.Runtime.InteropServices;
using System.Text;
using Passenger.Core;

namespace Passenger.Workspace;

public static partial class ScriptNames
{
    /// <summary>What a string stands for where it is.</summary>
    private enum Place
    {
        Any,
        Classes,
        Selector,
        Id,
    }

    /// <summary>What is open at a place: a bracket, a template's text, or the code put into one (<c>${…}</c>).</summary>
    private enum Within
    {
        Round,
        Square,
        Curly,
        Template,
        Hole,
    }

    /// <summary>One of those open. A template's: the '`' it opens at, what it stands for, whether it is joined to a string
    /// before it, and where its holes begin among those kept; a hole's: where it opens, and the names found before it.</summary>
    private record struct Opening(Within Kind, Place Holds, int At)
    {
        public bool Joined { get; init; }
        public int Holes { get; init; }
        public int Names { get; init; }

        /// <summary>Whether a '{' opens an object, whose keys may be classes.</summary>
        public bool Keyed { get; init; }

        /// <summary>What a template's own text holds, which says how it is read.</summary>
        public bool Escaped { get; set; }
        public bool Tagged { get; set; }
        public bool Valued { get; set; }
    }

    private enum Token
    {
        None,
        Word,
        Text,
        Mark,
    }

    /// <summary>One pass over a script: what is open is kept in a stack of its own, so no depth ends it, and each quote that
    /// closes nowhere on its line is remembered, so none is looked for twice. A template left open by the script's end is none
    /// (a lone '`' in a comment's place or a page's text): the script is read once more from past the first such, and that
    /// time one left open ends with the script.</summary>
    private sealed class Reader(string script, StyleReading reading)
    {
        /// <summary>How many tokens are kept behind the place read, as many as <c>const styles = require(</c> is.</summary>
        private const int Kept = 8;

        private readonly List<StyleName> names = [];
        private readonly List<StyleGuess> guesses = [];
        private readonly List<(string Address, string? Binding)> sheets = [];
        private readonly List<Opening> open = [];

        /// <summary>The holes of the templates open, each one's after those of the one it is in.</summary>
        private readonly List<(int Start, int End)> holes = [];

        /// <summary>The tokens just before the place read, the last at <see cref="count"/> - 1 round the ring.</summary>
        private readonly (Token Kind, int Start, int End)[] tokens = new (Token, int, int)[Kept];
        private int count;

        /// <summary>The curly brackets open, holes among them (with none, a '}' closes nothing), and the templates.</summary>
        private int curly;
        private int templates;

        /// <summary>Up to where on its line no quote of each kind, and no regular expression, closes.</summary>
        private int noSingle;
        private int noDouble;
        private int noPattern;

        /// <summary>What was found, and the tokens before it, as the outermost template open opened.</summary>
        private (int Names, int Guesses, int Sheets, int Count, int Curly) found;
        private readonly (Token Kind, int Start, int End)[] behind = new (Token, int, int)[Kept];

        public ScriptNaming Read()
        {
            bool again = false;
            int i = 0;
            while (true)
            {
                while (i < script.Length)
                {
                    int from = i;
                    i = open.Count > 0 && open[^1].Kind == Within.Template ? InTemplate(i) : InCode(i);
                    reading.Over(i - from);
                }
                int first = open.FindIndex(o => o.Kind == Within.Template);
                if (first < 0)
                {
                    break;
                }
                if (again)
                {
                    // Each one's own text goes up to what was being put into it.
                    int end = script.Length;
                    while (open.Count > first)
                    {
                        if (open[^1].Kind == Within.Template)
                        {
                            Close(end);
                            continue;
                        }
                        end = open[^1].At;
                        open.RemoveAt(open.Count - 1);
                    }
                    break;
                }
                again = true;
                i = open[first].At + 1;
                Forget(first);
            }
            return new ScriptNaming(new StyleNaming(names, guesses), sheets);
        }

        /// <summary>What was read since the outermost template opened let go of.</summary>
        private void Forget(int first)
        {
            open.RemoveRange(first, open.Count - first);
            holes.Clear();
            names.RemoveRange(found.Names, names.Count - found.Names);
            guesses.RemoveRange(found.Guesses, guesses.Count - found.Guesses);
            sheets.RemoveRange(found.Sheets, sheets.Count - found.Sheets);
            behind.CopyTo(tokens, 0);
            (count, curly, templates) = (found.Count, found.Curly, 0);
            (noSingle, noDouble, noPattern) = (0, 0, 0);
        }

        /// <summary>One step through a template's text, to what closes it or is put into it.</summary>
        private int InTemplate(int i)
        {
            ref Opening template = ref CollectionsMarshal.AsSpan(open)[^1];
            while (i < script.Length)
            {
                char c = script[i];
                if (c == '`')
                {
                    Close(i);
                    return i + 1;
                }
                if (c == '$' && i + 1 < script.Length && script[i + 1] == '{')
                {
                    // What is put in as a word of its own is as whole as what stands around it.
                    bool apart = i == template.At + 1 || char.IsWhiteSpace(script[i - 1]);
                    open.Add(new Opening(Within.Hole, apart && template.Holds == Place.Classes ? Place.Classes : Place.Any, i) { Names = names.Count });
                    curly++;
                    Mark(i, i + 2);
                    return i + 2;
                }
                template.Escaped |= c == '\\';
                template.Tagged |= c == '<';
                template.Valued |= c == '=';
                i += c == '\\' ? 2 : 1;
            }
            return i;
        }

        /// <summary>One token of code passed, or what is between them.</summary>
        private int InCode(int i)
        {
            char c = script[i];
            char next = i + 1 < script.Length ? script[i + 1] : '\0';
            if (char.IsWhiteSpace(c))
            {
                return Blank(script, i);
            }
            if (c == '/' && next is '/' or '*')
            {
                int end = next == '/' ? script.IndexOf('\n', i) : script.IndexOf("*/", i + 2, StringComparison.Ordinal);
                return end < 0 ? script.Length : next == '/' ? end : end + 2;
            }
            if (IsWord(c))
            {
                int end = i + 1;
                while (end < script.Length && IsWord(script[end]))
                {
                    end++;
                }
                Took(Token.Word, i, end);
                Key(i, end);
                return end;
            }
            switch (c)
            {
                case '"' or '\'':
                    if (Closing(i, c, ref (c == '"' ? ref noDouble : ref noSingle)) is not { } close)
                    {
                        return i + 1;
                    }
                    Said(i, close, Standing(Holding), AfterPlus);
                    Took(Token.Text, i, close + 1);
                    return close + 1;
                case '`':
                    if (templates++ == 0)
                    {
                        found = (names.Count, guesses.Count, sheets.Count, count, curly);
                        tokens.CopyTo(behind, 0);
                    }
                    open.Add(new Opening(Within.Template, Standing(Holding), i) { Joined = AfterPlus, Holes = holes.Count });
                    return i + 1;
                case '/' when BeginsValue() && Closing(i, '/', ref noPattern) is { } ends:
                    Took(Token.Text, i, ends + 1);
                    return ends + 1;
                case '(' or '[' or '{':
                    Place holds = Holds(c);
                    // JSX's className={…} holds an expression; any other '{' there opens an object, class: { … } one too.
                    bool container = GivesClasses() && !Is(0, Token.Mark, ":");
                    open.Add(new Opening(c == '(' ? Within.Round : c == '[' ? Within.Square : Within.Curly, holds, i) { Keyed = c == '{' && holds == Place.Classes && !container });
                    curly += c == '{' ? 1 : 0;
                    Mark(i, i + 1);
                    return i + 1;
                case ')' or ']':
                    if (open.Count > 0 && open[^1].Kind is Within.Round or Within.Square)
                    {
                        open.RemoveAt(open.Count - 1);
                    }
                    Mark(i, i + 1);
                    return i + 1;
                case '}':
                    return Curled(i);
                default:
                    int past = i + 1;
                    if (c == '?' && next == '.')
                    {
                        past++;
                    }
                    else if (c is '=' or '!' or '+' or '<' or '>')
                    {
                        while (past < script.Length && script[past] is '=' or '!' or '+' or '<' or '>')
                        {
                            past++;
                        }
                    }
                    Mark(i, past);
                    return past;
            }
        }

        /// <summary>Past a '}', which closes the nearest curly bracket or hole open, with what was left open in it.</summary>
        private int Curled(int i)
        {
            if (curly == 0)
            {
                Mark(i, i + 1);
                return i + 1;
            }
            while (open[^1].Kind is not (Within.Curly or Within.Hole))
            {
                open.RemoveAt(open.Count - 1);
            }
            Opening closed = open[^1];
            open.RemoveAt(open.Count - 1);
            curly--;
            if (closed.Kind == Within.Curly)
            {
                Mark(i, i + 1);
                return i + 1;
            }
            holes.Add((closed.At, i + 1));
            if (closed.Holds == Place.Classes && i + 1 < script.Length && script[i + 1] != '`' && !char.IsWhiteSpace(script[i + 1]))
            {
                // The word goes on after it, so what it gives is no whole class.
                foreach (StyleName part in CollectionsMarshal.AsSpan(names)[closed.Names..])
                {
                    guesses.Add(new StyleGuess(part.Name, string.Empty, part.Start, part.Length, part.Name, part.Id));
                }
                names.RemoveRange(closed.Names, names.Count - closed.Names);
            }
            return i + 1;
        }

        /// <summary>The template open ends at a place: what it says, then what is around it goes on.</summary>
        private void Close(int at)
        {
            Opening template = open[^1];
            open.RemoveAt(open.Count - 1);
            templates--;
            ReadOnlySpan<(int Start, int End)> put = CollectionsMarshal.AsSpan(holes)[template.Holes..];
            CodeString said = new(script, template.At + 1, at, put, template.Joined, Goes(at + 1));
            Said(said, Compared(template.Holds, at + 1), template.Escaped, template.Tagged && template.Valued);
            holes.RemoveRange(template.Holes, holes.Count - template.Holes);
            Took(Token.Text, template.At, Math.Min(at + 1, script.Length));
        }

        /// <summary>Where a quote or a regular expression that opens at a place closes on its line; null for one that opens
        /// none, as a quote in a page's text, which is kept (<paramref name="none"/>) for the rest of its line.</summary>
        private int? Closing(int at, char close, ref int none)
        {
            if (at < none)
            {
                return null;
            }
            bool listed = false;
            int i = at + 1;
            while (i < script.Length && script[i] != '\n')
            {
                char c = script[i];
                if (c == close && !listed)
                {
                    reading.Over(i - at);
                    return i;
                }
                // A '/' in a regular expression's list of characters is one of them.
                listed = close == '/' && (c == '[' || (listed && c != ']'));
                i += c == '\\' ? 2 : 1;
            }
            reading.Over(i - at);
            none = i;
            return null;
        }

        /// <summary>A quoted string: what it imports, else what it says.</summary>
        private void Said(int at, int close, Place place, bool joined)
        {
            ReadOnlySpan<char> text = script.AsSpan(at + 1, close - at - 1);
            int query = text.IndexOf('?');
            ReadOnlySpan<char> address = query < 0 ? text : text[..query];
            reading.Over(text.Length);
            if (Importing(out string? binding) && address.ToString() is var sheet && StyleNames.SyntaxOf(sheet) is not null)
            {
                sheets.Add((sheet, binding));
                return;
            }
            Said(new CodeString(script, at + 1, close, [], joined, Goes(close + 1)), Compared(place, close + 1), text.Contains('\\'), text.Contains('<') && text.Contains('='));
        }

        /// <summary>What a string says, in its place: names where that takes them, else what it may give.</summary>
        private void Said(CodeString said, Place place, bool escaped, bool markup)
        {
            if (said.End <= said.Start)
            {
                return;
            }
            // An escape shifts its characters: what it says is left to a person.
            if (escaped)
            {
                StringNames.Perhaps(said, reading, guesses);
                return;
            }
            if (markup)
            {
                Markup(said);
            }
            if (place is Place.Classes or Place.Id)
            {
                foreach (StringNames.Word word in StringNames.WordsOf(said, reading).Where(w => w.Whole))
                {
                    names.Add(new StyleName(script[word.Start..word.End], place == Place.Id, word.Start, word.End - word.Start, StyleWriting.Plain));
                }
                StringNames.Perhaps(said, reading, guesses, partsAlone: true);
            }
            else if (place == Place.Selector && said.Holes.IsEmpty && script.AsSpan(said.Start, said.End - said.Start).TrimStart() is not ['<', ..])
            {
                foreach (StyleName name in CssRules.Selected(script[said.Start..said.End], reading).Names)
                {
                    names.Add(name with { Start = name.Start + said.Start, Writing = name.Writing == StyleWriting.Plain ? StyleWriting.Plain : StyleWriting.ScriptSelector });
                }
            }
            else
            {
                StringNames.Perhaps(said, reading, guesses);
            }
        }

        /// <summary>The markup a string holds, read with a mark in each hole's place, as what is put into it is read by itself.</summary>
        private void Markup(CodeString said)
        {
            StringBuilder written = new();
            // Where each stretch of its own text begins, as written and in the script.
            List<(int At, int From)> stretches = [(0, said.Start)];
            int from = said.Start;
            foreach ((int start, int end) in said.Holes)
            {
                written.Append(script, from, start - from).Append(MarkupTags.Hole);
                stretches.Add((written.Length, end));
                from = end;
            }
            string text = written.Append(script, from, said.End - from).ToString();
            StyleNaming naming = MarkupTags.InScript(text, reading);
            names.AddRange(naming.Names.Select(n => n with { Start = Back(n.Start) }));
            guesses.AddRange(naming.Guesses.Select(g => g with { Start = Back(g.Start), Length = Back(g.Start + g.Length) - Back(g.Start) }));

            int Back(int at) => stretches[Sorted.FirstAfter(stretches, s => s.At, at) - 1] is var stretch ? stretch.From + at - stretch.At : 0;
        }

        /// <summary>Whether a string is joined to what comes after it by a '+'.</summary>
        private bool Goes(int after)
        {
            int at = Blank(script, after);
            reading.Over(Math.Max(0, at - after));
            return at < script.Length && script[at] == '+' && (at + 1 >= script.Length || script[at + 1] is not ('+' or '='));
        }

        /// <summary>What a string stands for where it is, one compared to what comes after it being no class for that.</summary>
        private Place Compared(Place place, int after)
        {
            int at = Blank(script, after);
            reading.Over(Math.Max(0, at - after));
            return at + 1 < script.Length && script[at] is '=' or '!' && script[at + 1] == '=' ? Place.Any : place;
        }

        /// <summary>The key of an object in a class list, one written without quotes, may be a class: renamed, it may need them.</summary>
        private void Key(int start, int end)
        {
            if (open.Count == 0 || !open[^1].Keyed || Before(1) is not (Token.Mark, int mark, _) || script[mark] is not ('{' or ','))
            {
                return;
            }
            int after = Blank(script, end);
            reading.Over(after - end);
            if (after < script.Length && script[after] is ':' or ',' or '}')
            {
                string name = script[start..end];
                guesses.Add(new StyleGuess(name, string.Empty, start, end - start, name, false));
            }
        }

        // What stands before a place, by its tokens.

        private void Mark(int start, int end) => Took(Token.Mark, start, end);

        private void Took(Token kind, int start, int end) => tokens[count++ & (Kept - 1)] = (kind, start, end);

        /// <summary>A token before the place read, 0 the last.</summary>
        private (Token Kind, int Start, int End) Before(int back) => back < Math.Min(count, Kept) ? tokens[(count - 1 - back) & (Kept - 1)] : default;

        private ReadOnlySpan<char> Written(int back) => Before(back) is var token ? script.AsSpan(token.Start, token.End - token.Start) : [];

        private bool Is(int back, Token kind, ReadOnlySpan<char> text) => Before(back).Kind == kind && Written(back).SequenceEqual(text);

        private Place Holding => open.Count > 0 ? open[^1].Holds : Place.Any;

        private bool AfterPlus => Is(0, Token.Mark, "+");

        /// <summary>Whether a value may begin where a '/' is, which then opens a regular expression: after no value, and no
        /// '&lt;' or '&gt;', whose '/' is a tag's.</summary>
        private bool BeginsValue() => Before(0).Kind switch
        {
            Token.None => true,
            Token.Word => BeforeValues.GetAlternateLookup<ReadOnlySpan<char>>().Contains(Written(0)),
            Token.Mark => Written(0) is not ([')', ..] or [']', ..] or ['}', ..] or [.., '<'] or [.., '>']) || Is(0, Token.Mark, "=>"),
            _ => false,
        };

        /// <summary>What a string stands for after what is before it, in brackets that hold <paramref name="within"/>: an object of
        /// classes' value is none, as its keys are.</summary>
        private Place Standing(Place within) => open.Count > 0 && open[^1].Keyed && Is(0, Token.Mark, ":") ? Place.Any
            : GivesClasses() || SetsAttribute("class") ? Place.Classes
            : GivesId() || SetsAttribute("id") ? Place.Id
            : Before(0).Kind == Token.Mark && Written(0) is "==" or "===" or "!=" or "!==" ? Place.Any : within;

        /// <summary>Whether what is before gives a value to a class, or compares one: an element's, a tag's in JSX, an object's
        /// made into one.</summary>
        private bool GivesClasses() => Before(0).Kind == Token.Mark && Written(0) is "=" or "+=" or "==" or "===" or "!=" or "!==" or ":"
            && (Is(1, Token.Word, "className") && !Is(2, Token.Mark, "-") || Is(1, Token.Word, "class") && !Is(2, Token.Mark, "-") && !Is(2, Token.Mark, ".") && !Is(2, Token.Mark, "?."));

        private bool GivesId() => Before(0).Kind == Token.Mark
            && (Written(0) is "=" or "==" or "===" or "!=" or "!==" && Is(1, Token.Word, "id") && (Is(2, Token.Mark, ".") || Is(2, Token.Mark, "?."))
                || Written(0) is "=" or ":" && Is(1, Token.Word, "htmlFor"));

        /// <summary>An attribute's value, set by the attribute's name.</summary>
        private bool SetsAttribute(ReadOnlySpan<char> name) => Is(0, Token.Mark, ",") && Before(1).Kind == Token.Text && Written(1) is [_, .. var attribute, _] && attribute.SequenceEqual(name)
            && Is(2, Token.Mark, "(") && Is(3, Token.Word, "setAttribute");

        /// <summary>Whether a string here is the address of what a script imports, and the name that is taken as, where one is.</summary>
        private bool Importing(out string? binding)
        {
            binding = null;
            if (Is(0, Token.Word, "import"))
            {
                return true;
            }
            if (Is(0, Token.Word, "from") && Before(1).Kind == Token.Word && (Is(2, Token.Word, "import") || Is(2, Token.Word, "as") && Is(3, Token.Mark, "*")))
            {
                binding = Written(1).ToString();
                return true;
            }
            if (!Is(0, Token.Mark, "(") || !Is(1, Token.Word, "require") && !Is(1, Token.Word, "import"))
            {
                return false;
            }
            if (Is(2, Token.Mark, "=") && Before(3).Kind == Token.Word && (Is(4, Token.Word, "const") || Is(4, Token.Word, "let") || Is(4, Token.Word, "var")))
            {
                binding = Written(3).ToString();
            }
            return true;
        }

        /// <summary>What a bracket holds: what its call takes, else for one in a class list's what that takes.</summary>
        private Place Holds(char bracket)
        {
            Token last = Before(0).Kind;
            if (bracket == '(' && last == Token.Word)
            {
                ReadOnlySpan<char> name = Written(0);
                return ClassCalls.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name)
                    || ListCalls.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name) && (Is(1, Token.Mark, ".") || Is(1, Token.Mark, "?.")) && Is(2, Token.Word, "classList") ? Place.Classes
                    : SelectorCalls.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name) ? Place.Selector
                    : name is "getElementById" ? Place.Id : Place.Any;
            }
            if (bracket != '(' && GivesClasses())
            {
                return Place.Classes;
            }
            // A conditional's brackets, an object's or a list's in a class list hold classes; a function's body and an index do not.
            bool index = bracket == '[' && (last is Token.Word or Token.Text || Is(0, Token.Mark, "]"));
            return Holding == Place.Classes && !index && !Is(0, Token.Mark, ")") && !Is(0, Token.Mark, "=>") ? Place.Classes : Place.Any;
        }
    }
}
