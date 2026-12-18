using System.Runtime.InteropServices;

namespace Passenger.Workspace;

/// <summary>The strings of C# that may give a class or an id, read without a parser: plain, verbatim, raw and interpolated
/// ones outside comments, those in an interpolation's code too, each whose words could all be names, and one a name goes on
/// from (<c>$"card-{kind}"</c>, <c>"card-" + kind</c>). One pass over the text, what is open kept in a stack of its own, so
/// no depth ends it. Pure.</summary>
public static class CSharpStrings
{
    /// <summary>The strings of a stretch of a file.</summary>
    public static IReadOnlyList<StyleGuess> Read(string text, int start, int end, StyleReading? reading = null) => new Reader(text, start, end, reading ?? new StyleReading()).Read();

    /// <summary>An interpolated string open: where what it says begins, its quotes and how many '{' open a hole in it, whether
    /// it is joined to one before it, and where its holes begin among those kept; the last of them where <paramref name="Hole"/>
    /// says it opened, with the curly brackets open in it.</summary>
    private record struct Interpolated(int Start, int Quotes, int Braces, bool Verbatim, bool Joined, int Holes)
    {
        public int Hole { get; set; } = -1;
        public int Curly { get; set; }
    }

    private sealed class Reader(string text, int start, int end, StyleReading reading)
    {
        private readonly List<StyleGuess> guesses = [];
        private readonly List<Interpolated> open = [];
        private readonly List<(int Start, int End)> holes = [];

        /// <summary>Whether a '+' is the last thing read, which joins a string to what comes before it.</summary>
        private bool plus;

        /// <summary>Up to where no plain string closes on its line, and whether no verbatim and no raw one does any more.</summary>
        private int noPlain;
        private bool noVerbatim;
        private bool noRaw;

        /// <summary>The guesses found as the outermost interpolated string open opened.</summary>
        private int found;

        public IReadOnlyList<StyleGuess> Read()
        {
            Pass(start);
            if (open.Count > 0)
            {
                // It closes nowhere, so it is no string yet: what comes after it is read once more, as code.
                int past = open[0].Start;
                guesses.RemoveRange(found, guesses.Count - found);
                open.Clear();
                holes.Clear();
                (plus, noPlain, noVerbatim, noRaw) = (false, 0, false, false);
                Pass(past);
            }
            return guesses;
        }

        private void Pass(int i)
        {
            while (i < end)
            {
                int from = i;
                i = Math.Min(end, open.Count > 0 && open[^1].Hole < 0 ? InText(i) : InCode(i));
                reading.Over(i - from);
            }
        }

        /// <summary>One token of code passed.</summary>
        private int InCode(int i)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                return i + 1;
            }
            char next = i + 1 < end ? text[i + 1] : '\0';
            if (c == '/' && next is '/' or '*')
            {
                int close = next == '/' ? text.IndexOf('\n', i, end - i) : text.IndexOf("*/", i + 2, end - i - 2, StringComparison.Ordinal);
                return close < 0 ? end : next == '/' ? close : close + 2;
            }
            if (c is '"' or '$' or '@')
            {
                int quote = i;
                while (quote < end && text[quote] is '$' or '@')
                {
                    quote++;
                }
                if (quote < end && text[quote] == '"')
                {
                    return Opened(i, quote);
                }
                plus = false;
                return quote;
            }
            if (c == '\'')
            {
                // A character, at most '\U0010FFFF' long: a longer one is a page's text in a component's code.
                int close = text.AsSpan(i + 1, Math.Min(12, end - i - 1)).IndexOf('\'') is var length and > 0 ? i + 1 + length : -1;
                close = close == i + 2 && next == '\\' && close + 1 < end && text[close + 1] == '\'' ? close + 1 : close;
                plus = false;
                return close < 0 || (next != '\\' && close != i + 2) ? i + 1 : close + 1;
            }
            if (open.Count > 0 && c is '{' or '}')
            {
                return Curled(i);
            }
            plus = c == '+';
            return i + 1;
        }

        /// <summary>Past a curly bracket in a string's hole, the hole closed by the one that ends it.</summary>
        private int Curled(int i)
        {
            ref Interpolated held = ref CollectionsMarshal.AsSpan(open)[^1];
            plus = false;
            if (text[i] == '{')
            {
                held.Curly++;
                return i + 1;
            }
            if (held.Curly > 0)
            {
                held.Curly--;
                return i + 1;
            }
            int past = i + 1;
            while (past < end && past - i < held.Braces && text[past] == '}')
            {
                past++;
            }
            holes.Add((held.Hole, past));
            held.Hole = -1;
            return past;
        }

        /// <summary>A string opens, its marks from <paramref name="at"/> and its quotes from <paramref name="quote"/>: past it, or
        /// into what it says where code is put into it.</summary>
        private int Opened(int at, int quote)
        {
            ReadOnlySpan<char> marks = text.AsSpan(at, quote - at);
            int braces = marks.Count('$');
            bool verbatim = marks.Contains('@');
            int quotes = Run(quote, '"');
            (bool joined, plus) = (plus, false);
            if (quotes < 3 || verbatim)
            {
                if (quotes == 2)
                {
                    return quote + 2;
                }
                quotes = 1;
            }
            if (braces > 0)
            {
                found = open.Count == 0 ? guesses.Count : found;
                open.Add(new Interpolated(quote + quotes, quotes, quotes > 1 ? braces : 1, verbatim, joined, holes.Count));
                return quote + quotes;
            }
            if (Closing(quote + quotes, quotes, verbatim) is not { } close)
            {
                return quote + quotes;
            }
            Said(quote + quotes, close, [], joined, close + quotes);
            return close + quotes;
        }

        /// <summary>Where a string with no holes closes, what it says beginning at a place; null for one that closes nowhere.</summary>
        private int? Closing(int from, int quotes, bool verbatim)
        {
            if (quotes > 1 ? noRaw : verbatim ? noVerbatim : from < noPlain)
            {
                return null;
            }
            int i = from;
            while (i < end && (verbatim || quotes > 1 || text[i] != '\n'))
            {
                if (text[i] != '"')
                {
                    i += text[i] == '\\' && quotes == 1 && !verbatim ? 2 : 1;
                    continue;
                }
                int run = Run(i, '"');
                if (quotes == 1 ? !verbatim || run % 2 == 1 : run >= quotes)
                {
                    int close = quotes == 1 && !verbatim ? i : i + run - quotes;
                    reading.Over(close - from);
                    return close;
                }
                i += run;
            }
            reading.Over(i - from);
            noRaw |= quotes > 1;
            noVerbatim |= verbatim;
            noPlain = quotes > 1 || verbatim ? noPlain : i;
            return null;
        }

        /// <summary>Through an interpolated string's own text, to what closes it or is put into it.</summary>
        private int InText(int i)
        {
            ref Interpolated held = ref CollectionsMarshal.AsSpan(open)[^1];
            bool plain = held.Quotes == 1 && !held.Verbatim;
            while (i < end)
            {
                char c = text[i];
                if (c == '"')
                {
                    int run = Run(i, '"');
                    bool closes = plain || (held.Quotes == 1 ? run % 2 == 1 : run >= held.Quotes);
                    if (closes)
                    {
                        int close = plain ? i : i + run - held.Quotes;
                        Interpolated said = held;
                        open.RemoveAt(open.Count - 1);
                        Said(said.Start, close, CollectionsMarshal.AsSpan(holes)[said.Holes..], said.Joined, close + said.Quotes);
                        holes.RemoveRange(said.Holes, holes.Count - said.Holes);
                        return close + said.Quotes;
                    }
                    i += run;
                }
                else if (c == '{')
                {
                    int run = Run(i, '{');
                    if (held.Quotes == 1 ? run % 2 == 1 : run >= held.Braces)
                    {
                        held.Hole = i + run - held.Braces;
                        return i + run;
                    }
                    i += run;
                }
                else if (c == '\n' && plain)
                {
                    // It closes nowhere on its line: no string.
                    holes.RemoveRange(held.Holes, holes.Count - held.Holes);
                    open.RemoveAt(open.Count - 1);
                    return i;
                }
                else
                {
                    i += c == '\\' && plain ? 2 : 1;
                }
            }
            return i;
        }

        private void Said(int from, int close, ReadOnlySpan<(int Start, int End)> put, bool joined, int after)
        {
            int next = after;
            while (next < end && char.IsWhiteSpace(text[next]))
            {
                next++;
            }
            reading.Over(next - after);
            bool goesOn = next < end && text[next] == '+' && (next + 1 >= end || text[next + 1] is not ('+' or '='));
            StringNames.Perhaps(new CodeString(text, from, close, put, joined, goesOn), reading, guesses);
        }

        /// <summary>How many of a character stand in a row from a place.</summary>
        private int Run(int at, char of)
        {
            int length = text.AsSpan(at, end - at).IndexOfAnyExcept(of);
            return length < 0 ? end - at : length;
        }
    }
}
