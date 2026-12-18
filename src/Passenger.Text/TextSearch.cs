using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>What a search looks for: the text, and its three toggles.</summary>
public readonly record struct SearchQuery(string Text, bool MatchCase = false, bool WholeWords = false, bool Regex = false)
{
    public bool IsEmpty => Text.Length == 0;
}

/// <summary>Finding every match of a query in a snapshot, and the replacement each one takes. A regex that does not
/// parse finds nothing and says why instead of throwing, and one that runs past its time stops and says so. The text is
/// searched with each "\r\n" read as "\n", as the editor's lines are, so `$` finds a CRLF line's end and `\s`
/// never takes half of its break; `^` is every line's start but the empty end after the last break. Every regex time
/// limit in Passenger's code is one of this class's, <see cref="AtOnce"/> or <see cref="Apart"/>, which a process whose
/// answers may not hang on the wall clock lifts (<see cref="LiftTimeLimits"/>).</summary>
public static partial class TextSearch
{
    /// <summary>The most matches a search reports, so a one-letter query in a huge file stays quick;
    /// the count says "1000+" past it.</summary>
    public const int MaxMatches = 1000;

    /// <summary>How long a regex's search of a text may run on the UI thread, its matches together, so the window never
    /// waits on one long: a search that stops there is run again off the UI thread under <see cref="Apart"/>. 250 ms, none
    /// once lifted.</summary>
    public static TimeSpan AtOnce => limited ? TimeSpan.FromMilliseconds(250) : Regex.InfiniteMatchTimeout;

    /// <summary>The variable that gives <see cref="Apart"/> in milliseconds.</summary>
    [IdentifierHome]
    public const string ApartVariable = "PASSENGER_REGEX_TIMEOUT_MS";

    /// <summary>How long a regex's search of a text may run off the UI thread, its matches together: far past the few
    /// hundred milliseconds a busy machine keeps a quick search waiting, so only a regex backtracking without end
    /// (`(a+)+b` over a long run of a's) stops. 5 s, or what <see cref="ApartVariable"/> gives; a value there that is no
    /// whole number of milliseconds above 0 is fatal. None once lifted.</summary>
    public static TimeSpan Apart => limited ? EnvironmentValues.Milliseconds(ApartVariable, TimeSpan.FromSeconds(5)) : Regex.InfiniteMatchTimeout;

    private static volatile bool limited = true;

    /// <summary>Lifts <see cref="AtOnce"/> and <see cref="Apart"/> for the rest of the process, where a match must end as
    /// its code ends it however long a busy machine keeps it waiting: the unit tests', which give the same answer every run.</summary>
    public static void LiftTimeLimits() => limited = false;

    private static readonly ConcurrentDictionary<string, byte> heldPastLimit = new(StringComparer.Ordinal);

    /// <summary>For a test, in place of a machine slow enough: every regex whose pattern holds <paramref name="marker"/>
    /// stops at its first match as one past its time limit does, until the hold is disposed.</summary>
    public static IDisposable HoldPastLimit(string marker)
    {
        heldPastLimit[marker] = 0;
        return new PastLimit(marker);
    }

    /// <summary>Throws as a regex past its time limit does where a test holds its pattern there (<see cref="HoldPastLimit"/>).</summary>
    internal static void StopIfHeld(string pattern, string input)
    {
        if (!heldPastLimit.IsEmpty && heldPastLimit.Keys.Any(marker => pattern.Contains(marker, StringComparison.Ordinal)))
        {
            throw new RegexMatchTimeoutException(input, pattern, TimeSpan.FromMilliseconds(250));
        }
    }

    /// <summary>The matches of a regex given a time limit of <see cref="AtOnce"/> or <see cref="Apart"/>, read as they are
    /// enumerated; past its limit (or held there, <see cref="HoldPastLimit"/>) it throws a
    /// <see cref="RegexMatchTimeoutException"/>.</summary>
    public static MatchCollection MatchesOf(Regex regex, string input)
    {
        StopIfHeld(regex.ToString(), input);
        return regex.Matches(input);
    }

    private sealed class PastLimit(string marker) : IDisposable
    {
        public void Dispose() => heldPastLimit.TryRemove(marker, out _);
    }

    /// <summary>A regex a person or a program wrote (a schema's pattern) made once to match many texts: on the linear
    /// engine where its constructs allow, else held to <paramref name="within"/>, as <see cref="IsWrittenMatch"/> reads one.
    /// A pattern that does not parse throws an <see cref="ArgumentException"/>.</summary>
    public static Regex Written(string pattern, RegexOptions options, TimeSpan within)
    {
        try
        {
            return new Regex(pattern, options | RegexOptions.NonBacktracking, within);
        }
        catch (NotSupportedException)
        {
            // A backreference, a lookaround or an atomic group, which only backtracking reads.
            return new Regex(pattern, options, within);
        }
    }

    /// <summary>Whether a text holds a match of a regex a person or a program wrote (an expectation, a schema's pattern): on
    /// the linear engine where its constructs allow, else held to <paramref name="within"/> (<see cref="AtOnce"/> on the
    /// UI thread, <see cref="Apart"/> off it), past which it throws a <see cref="RegexMatchTimeoutException"/>. A pattern
    /// that does not parse throws an <see cref="ArgumentException"/>.</summary>
    public static bool IsWrittenMatch(string text, string pattern, RegexOptions options, TimeSpan within)
    {
        StopIfHeld(pattern, text);
        try
        {
            return System.Text.RegularExpressions.Regex.IsMatch(text, pattern, options | RegexOptions.NonBacktracking, within);
        }
        catch (NotSupportedException)
        {
            // A backreference, a lookaround or an atomic group, which only backtracking reads.
            return System.Text.RegularExpressions.Regex.IsMatch(text, pattern, options, within);
        }
    }

    /// <summary>Every match of a query, a regex's search stopping past <paramref name="within"/> (<see cref="AtOnce"/> on
    /// the UI thread, <see cref="Apart"/> off it); past <paramref name="limit"/>, those around <paramref name="near"/>
    /// (<see cref="Kept"/>).</summary>
    public static SearchResult FindAll(TextSnapshot snapshot, SearchQuery query, TimeSpan within, int limit = MaxMatches, int near = 0)
    {
        if (query.IsEmpty)
        {
            return SearchResult.None;
        }
        SearchPattern pattern;
        try
        {
            pattern = SearchPattern.For(query, within);
        }
        catch (ArgumentException error)
        {
            return new SearchResult([], false, SystemFailures.Of(error));
        }
        return FindAll(snapshot, pattern, limit, near);
    }

    /// <summary>The places of a whole word chosen in a text (<see cref="TextNavigation.IsWholeWord"/>): each copy of it
    /// standing as a whole word, its case matched, as Find's Words finds them, the chosen one among them. Past
    /// <paramref name="limit"/>, the run of that many around the chosen one; none for a range that is no whole word.</summary>
    public static IReadOnlyList<TextRange> PlacesOfWord(TextSnapshot text, TextRange chosen, int limit = MaxMatches)
    {
        if (!TextNavigation.IsWholeWord(text, chosen))
        {
            return [];
        }
        IReadOnlyList<TextRange> all = FindAll(text, new SearchQuery(text.GetText(chosen), MatchCase: true, WholeWords: true), Apart, int.MaxValue).Matches;
        if (all.Count <= limit)
        {
            return all;
        }
        int first = Math.Clamp(Sorted.FirstAtOrAfter(all, static r => r.Start, chosen.Start) - (limit / 2), 0, all.Count - limit);
        TextRange[] around = new TextRange[limit];
        for (int i = 0; i < limit; i++)
        {
            around[i] = all[first + i];
        }
        return around;
    }

    /// <summary>Every match of a pattern read once for a search of many texts: plain text a block at a time where it lies,
    /// a regex over the text read as lines once while the snapshot stands (<see cref="Lines"/>); past
    /// <paramref name="limit"/>, those around <paramref name="near"/> (<see cref="Kept"/>).</summary>
    public static SearchResult FindAll(TextSnapshot snapshot, SearchPattern pattern, int limit = MaxMatches, int near = 0)
    {
        bool crlf = snapshot.LineCount > 1 && snapshot.GetLine(0).BreakLength == 2;
        if (pattern.Literal)
        {
            return Blocks(snapshot, pattern, new Kept(limit, near), crlf) with { TextLength = snapshot.Length };
        }
        Lines lines = Lines.Of(snapshot);
        try
        {
            return Found(lines.Text, lines.Returns, pattern, new Kept(limit, near), pattern.Groups ? new FoundText(pattern, snapshot, null) : null, crlf) with { TextLength = snapshot.Length };
        }
        finally
        {
            Lines.Keep(lines);
        }
    }

    /// <summary>Every match of a pattern in a text no document holds (a closed file's, read once), searched where it lies
    /// but by a regex in a text of "\r\n" breaks, which reads it as lines.</summary>
    public static SearchResult FindAll(string text, SearchPattern pattern, int limit = MaxMatches)
    {
        int newline = text.IndexOf('\n', StringComparison.Ordinal);
        bool crlf = newline > 0 && text[newline - 1] == '\r';
        FoundText? found = pattern.Groups ? new FoundText(pattern, null, text) : null;
        if (pattern.Literal || !text.Contains("\r\n", StringComparison.Ordinal))
        {
            return Found(text, [], pattern, new Kept(limit, 0), found, crlf) with { TextLength = text.Length };
        }
        Lines lines = Lines.Of(text);
        try
        {
            return Found(lines.Text, lines.Returns, pattern, new Kept(limit, 0), found, crlf) with { TextLength = text.Length };
        }
        finally
        {
            Lines.Keep(lines);
        }
    }

    /// <summary>A plain query's matches, each as long as its text, found a block at a time in a window from the shared pool
    /// that holds what Words' lookarounds read either side of the block's (<see cref="Behind"/> before, a character
    /// after) and its last match's end: one a block's end cuts, or one the window's end took for a word's, is found
    /// again whole in the next.</summary>
    private static SearchResult Blocks(TextSnapshot snapshot, SearchPattern pattern, Kept matches, bool crlf)
    {
        int length = snapshot.Length;
        int needle = pattern.Length;
        char[] window = ArrayPool<char>.Shared.Rent(Math.Min(length, Math.Max(1 << 14, 2 * (needle + Behind))));
        // The whole text where the window holds it, else what it holds beside the lookbehind's read and a cut match.
        int block = window.Length >= length ? length : Math.Max(1, window.Length - needle - Behind);
        try
        {
            int next = 0;
            for (int start = 0; start < length; start += block)
            {
                int end = Math.Min(start + block, length);
                if (next >= end)
                {
                    continue;
                }
                int from = Math.Max(start - Behind, 0);
                Span<char> read = window.AsSpan(0, Math.Min(end + needle, length) - from);
                snapshot.CopyTo(from, read);
                foreach (ValueMatch match in pattern.Regex.EnumerateMatches(read, Math.Max(start, next) - from))
                {
                    int at = from + match.Index;
                    if (at >= end)
                    {
                        break;
                    }
                    if (!matches.Add(new TextRange(at, match.Length)))
                    {
                        return matches.Result(truncated: true) with { Crlf = crlf };
                    }
                    next = at + match.Length;
                }
            }
        }
        finally
        {
            ArrayPool<char>.Shared.Return(window);
        }
        return matches.Result(truncated: false) with { Crlf = crlf };
    }

    /// <summary>Every match of a pattern in a text read as lines, each placed in the text itself past the '\r's
    /// <paramref name="returns"/> says were left out before it; a regex's search stopping past its time.</summary>
    private static SearchResult Found(ReadOnlySpan<char> text, ReadOnlySpan<int> returns, SearchPattern pattern, Kept matches, FoundText? found, bool crlf)
    {
        int passed = 0;
        long started = Stopwatch.GetTimestamp();
        try
        {
            StopIfHeld(pattern.Regex.ToString(), string.Empty);
            // An empty match counts (`^` is a line's start), and the next is looked for past it.
            foreach (ValueMatch match in pattern.Regex.EnumerateMatches(text))
            {
                int start = Original(match.Index, returns, ref passed);
                if (!matches.Add(TextRange.FromBounds(start, Original(match.Index + match.Length, returns, ref passed))))
                {
                    return matches.Result(truncated: true) with { Found = found, Crlf = crlf };
                }
                // The regex gives each match its time, and the matches together have no more.
                if (pattern.Within is { } within && Stopwatch.GetElapsedTime(started) > within)
                {
                    return SearchResult.TimedOut(matches.Result(truncated: true), found, crlf);
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return SearchResult.TimedOut(matches.Result(truncated: true), found, crlf);
        }
        return matches.Result(truncated: false) with { Found = found, Crlf = crlf };
    }

    /// <summary>The matches a search keeps, found in order, at most a limit of them: the first, or about a place (near)
    /// the latest before it, at most half of the limit where more come after it, then those from it on; how many it
    /// passed before the first it keeps is <see cref="SearchResult.Before"/>, so a search near the caret holds the matches
    /// either side of it however many come earlier in the text.</summary>
    private sealed class Kept(int limit, int near)
    {
        private readonly List<TextRange> matches = [];

        /// <summary>Where the matches kept begin in <see cref="matches"/>: those before it were passed.</summary>
        private int head;
        private int passed;

        /// <summary>How many of those kept start before the place they are kept about.</summary>
        private int before;

        private int Count => matches.Count - head;

        /// <summary>Takes the next match found, the earliest kept passed for it where the window slides; false, keeping
        /// nothing more, once the limit is kept about the place.</summary>
        public bool Add(TextRange match)
        {
            if (Count == limit)
            {
                if (limit == 0 || (match.Start >= near && before <= limit / 2))
                {
                    return false;
                }
                if (matches[head].Start < near)
                {
                    before--;
                }
                head++;
                passed++;
                if (head >= Math.Max(limit, 64))
                {
                    matches.RemoveRange(0, head);
                    head = 0;
                }
            }
            matches.Add(match);
            if (match.Start < near)
            {
                before++;
            }
            return true;
        }

        public SearchResult Result(bool truncated) =>
            new(head == 0 ? matches : matches.GetRange(head, Count), truncated, null) { Before = passed };
    }

    /// <summary>An offset of the text read as lines in the text itself: past every '\r' left out before it, so a match
    /// that ends at a line's end ends before its whole break and one that takes the break takes both halves. Offsets come
    /// in order, <paramref name="passed"/> counting the '\r's before the last.</summary>
    private static int Original(int offset, ReadOnlySpan<int> returns, ref int passed)
    {
        while (passed < returns.Length && returns[passed] < offset)
        {
            passed++;
        }
        return offset + passed;
    }

    /// <summary>A text read as lines, each "\r\n" as "\n", into arrays from the shared pool, with where each '\r' left
    /// out was in offsets of the text read. One is kept for the next search, which reads a snapshot again only once it is
    /// another, so a regex typed over a file copies it once; a search takes it for itself until it gives it back.</summary>
    internal sealed class Lines
    {
        private static Lines? kept;
        private readonly WeakReference<TextSnapshot?> read = new(null);
        private char[] chars = [];
        private int[] returns = [];
        private int length;
        private int count;

        public ReadOnlySpan<char> Text => chars.AsSpan(0, length);

        /// <summary>Where each '\r' left out was, as offsets of <see cref="Text"/>: where its '\n' stands.</summary>
        public ReadOnlySpan<int> Returns => returns.AsSpan(0, count);

        public static Lines Of(TextSnapshot snapshot)
        {
            Lines lines = Interlocked.Exchange(ref kept, null) ?? new Lines();
            if (!lines.read.TryGetTarget(out TextSnapshot? was) || !ReferenceEquals(was, snapshot))
            {
                lines.Hold(snapshot.Length);
                snapshot.CopyTo(0, lines.chars.AsSpan(0, snapshot.Length));
                lines.Fold(snapshot.Length, snapshot.LineCount - 1);
                lines.read.SetTarget(snapshot);
            }
            return lines;
        }

        public static Lines Of(string text)
        {
            Lines lines = Interlocked.Exchange(ref kept, null) ?? new Lines();
            lines.read.SetTarget(null);
            lines.Hold(text.Length);
            text.CopyTo(lines.chars);
            lines.Fold(text.Length, text.AsSpan().Count('\n'));
            return lines;
        }

        /// <summary>Gives the lines back for the next search; the arrays of any given back meanwhile go back to the pool.</summary>
        public static void Keep(Lines lines) => Interlocked.Exchange(ref kept, lines)?.Release();

        private void Hold(int size)
        {
            if (chars.Length < size)
            {
                Give(chars);
                chars = ArrayPool<char>.Shared.Rent(size);
            }
        }

        /// <summary>Moves the text after each "\r\n"'s '\r' back over it, a run between two breaks at a time.</summary>
        private void Fold(int size, int breaks)
        {
            Span<char> text = chars.AsSpan(0, size);
            count = 0;
            int at = text.IndexOf("\r\n");
            if (at < 0)
            {
                length = size;
                return;
            }
            if (returns.Length < breaks)
            {
                Give(returns);
                returns = ArrayPool<int>.Shared.Rent(breaks);
            }
            int write = at;
            while (at >= 0)
            {
                returns[count++] = write;
                int next = text[(at + 2)..].IndexOf("\r\n");
                int end = next < 0 ? size : at + 2 + next;
                text[(at + 1)..end].CopyTo(text[write..]);
                write += end - at - 1;
                at = next < 0 ? -1 : end;
            }
            length = write;
        }

        private void Release()
        {
            Give(chars);
            Give(returns);
            chars = [];
            returns = [];
            read.SetTarget(null);
        }

        private static void Give<T>(T[] array)
        {
            if (array.Length > 0)
            {
                ArrayPool<T>.Shared.Return(array);
            }
        }
    }

    /// <summary>How many characters before a match Words' lookbehind reads: a word's character and the marks carrying it.</summary>
    private const int Behind = WordCharacters.Reach + 1;

    /// <summary>The regex a query finds with; a pattern that does not parse throws an <see cref="ArgumentException"/> whose
    /// message says why. Plain text takes no time limit: a literal between lookarounds of a few characters each never
    /// backtracks further than they reach.</summary>
    internal static Regex Build(SearchQuery query, TimeSpan within)
    {
        RegexOptions options = RegexOptions.CultureInvariant | RegexOptions.Multiline | (query.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
        string pattern = query.Regex ? RiderCarets(query.Text) : System.Text.RegularExpressions.Regex.Escape(query.Text);
        if (query.WholeWords)
        {
            // A group of its own, so both ends of an alternation are whole words: cat|dog finds no "catalog" or "hotdog".
            pattern = $"{WordCharacters.NotAfterWord}(?:{pattern}){WordCharacters.NotBeforeWord}";
        }
        if (query.Regex && pattern != query.Text)
        {
            // Read as typed first, so a problem quotes the person's pattern and a stray ')' cannot close the group above.
            _ = new Regex(query.Text, options);
        }
        return new Regex(pattern, options, query.Regex ? within : Regex.InfiniteMatchTimeout);
    }

    /// <summary>The pattern with each `^` anchor read as a line's start, but not the empty end after the text's last
    /// break, so prefixing every line leaves a file's final newline as it was.</summary>
    private static string RiderCarets(string pattern)
    {
        if (!pattern.Contains('^', StringComparison.Ordinal))
        {
            return pattern;
        }
        StringBuilder read = new(pattern.Length + 16);
        int classes = 0;
        bool dash = false;
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length)
            {
                // An escape is the character after it, or the two after \c (\c^ is a control character).
                int length = pattern[i + 1] == 'c' && i + 2 < pattern.Length ? 3 : 2;
                read.Append(pattern, i, length);
                i += length - 1;
                dash = false;
                continue;
            }
            if (c == '[' && (classes == 0 || dash))
            {
                // A class's own ^ negates it and a ] first in it is a literal; "-[" inside one subtracts a class.
                int start = i;
                if (i + 1 < pattern.Length && pattern[i + 1] == '^')
                {
                    i++;
                }
                if (i + 1 < pattern.Length && pattern[i + 1] == ']')
                {
                    i++;
                }
                read.Append(pattern, start, i - start + 1);
                classes++;
            }
            else if (c == ']' && classes > 0)
            {
                read.Append(c);
                classes--;
            }
            else if (c == '^' && classes == 0)
            {
                read.Append(@"(?:^(?!\z)|\A)");
            }
            else
            {
                read.Append(c);
            }
            dash = c == '-' && classes > 0;
        }
        return read.ToString();
    }
}

/// <summary>A query read once for a search of many texts (a folder's files, a table's cells): its regex, and how long a
/// regex's search of each text may run. The patterns of the last few queries are kept, so a query searched again, as each
/// key typed in a file searches it, is read once.</summary>
public sealed class SearchPattern
{
    private static readonly Lock gate = new();
    private static readonly SearchPattern?[] recent = new SearchPattern?[4];

    private readonly SearchQuery query;
    private readonly TimeSpan made;
    private Regex? untimed;

    private SearchPattern(SearchQuery query, TimeSpan within)
    {
        Regex = TextSearch.Build(query, within);
        Groups = query.Regex;
        Within = query.Regex && within != Regex.InfiniteMatchTimeout ? within : null;
        Literal = !query.Regex && query.Text.AsSpan().IndexOfAny('\r', '\n') < 0;
        Length = query.Text.Length;
        Walks = query.Regex && Regex.ToString().Contains(@"\G", StringComparison.Ordinal);
        this.query = query;
        made = within;
    }

    internal Regex Regex { get; }

    /// <summary>Whether a match fills a replacement's groups: the query is a regex.</summary>
    internal bool Groups { get; }

    /// <summary>How long a search of one text may run, its matches together; null for plain text, which has no limit, and
    /// where limits are lifted.</summary>
    internal TimeSpan? Within { get; }

    /// <summary>Whether each match is the query's text in a line, as long as it (<see cref="Length"/>): plain text without
    /// a line break, which reads the same in a text's "\r\n" lines as in its "\n" ones.</summary>
    internal bool Literal { get; }

    /// <summary>The query's length, a <see cref="Literal"/> match's.</summary>
    internal int Length { get; }

    /// <summary>Whether a match is found again only by walking the matches before it: the regex has \G, which holds where
    /// the last match ended.</summary>
    internal bool Walks { get; }

    /// <summary>The regex with no time limit, finding again matches it found within it.</summary>
    internal Regex Untimed
    {
        get
        {
            Regex? regex = untimed;
            if (regex is null)
            {
                regex = new Regex(Regex.ToString(), Regex.Options, Regex.InfiniteMatchTimeout);
                regex = Interlocked.CompareExchange(ref untimed, regex, null) ?? regex;
            }
            return regex;
        }
    }

    /// <summary>The pattern a query finds with, a regex's search of a text stopping past <paramref name="within"/>; a
    /// regex that does not parse throws an <see cref="ArgumentException"/> whose message says why.</summary>
    public static SearchPattern For(SearchQuery query, TimeSpan within)
    {
        lock (gate)
        {
            for (int i = 0; i < recent.Length; i++)
            {
                if (recent[i] is { } kept && kept.query == query && kept.made == within)
                {
                    Recent(kept, i);
                    return kept;
                }
            }
        }
        SearchPattern read = new(query, within);
        lock (gate)
        {
            Recent(read, recent.Length - 1);
        }
        return read;
    }

    /// <summary>Puts a pattern first among those kept, those before <paramref name="at"/> moving down one.</summary>
    private static void Recent(SearchPattern pattern, int at)
    {
        for (int i = at; i > 0; i--)
        {
            recent[i] = recent[i - 1];
        }
        recent[0] = pattern;
    }

    /// <summary>Whether a text holds a match; a regex running past its time throws a <see cref="RegexMatchTimeoutException"/>.</summary>
    public bool IsMatch(string text)
    {
        TextSearch.StopIfHeld(Regex.ToString(), text);
        return Regex.IsMatch(text);
    }
}

/// <summary>The text a regex's matches were found in, for the groups a replacement fills in: read as lines into a string,
/// and each match found again where it stood, its lookarounds, anchors and \b as they held, once a replacement asks for
/// one. Read on one thread at a time.</summary>
internal sealed class FoundText(SearchPattern pattern, TextSnapshot? snapshot, string? text)
{
    private string? lines;

    /// <summary>Where each '\r' left out of <see cref="lines"/> was in the text itself, in order.</summary>
    private int[] returns = [];

    /// <summary>Where each '\n' of <see cref="lines"/> after no '\r' is, in order, once a replacement asks.</summary>
    private int[]? lone;

    /// <summary>Every match in order up to the last asked for, for a pattern that <see cref="SearchPattern.Walks"/>.</summary>
    private List<Match>? walked;

    public Regex Regex => pattern.Regex;

    /// <summary>The text read as lines, each "\r\n" as "\n": what a match's groups and a replacement's $_ are of.</summary>
    public string Lines => lines ??= Read();

    /// <summary>An offset of the text itself in <see cref="Lines"/>: back past each '\r' left out before it.</summary>
    public int InLines(int offset)
    {
        _ = Lines;
        return offset - Sorted.FirstAtOrAfter<int>(returns, offset);
    }

    /// <summary>How many '\n's of <see cref="Lines"/> from <paramref name="from"/> to <paramref name="to"/> stand after
    /// no '\r'.</summary>
    public int Lone(int from, int to)
    {
        int[] at = lone ??= Lones(Lines);
        return Sorted.FirstAtOrAfter<int>(at, to) - Sorted.FirstAtOrAfter<int>(at, from);
    }

    /// <summary>Match <paramref name="index"/>, found at <paramref name="found"/> in the text itself.</summary>
    public Match Match(int index, TextRange found)
    {
        string read = Lines;
        if (pattern.Walks)
        {
            walked ??= [];
            while (walked.Count <= index)
            {
                walked.Add(walked.Count == 0 ? pattern.Untimed.Match(read) : walked[^1].NextMatch());
            }
            return walked[index];
        }
        return pattern.Untimed.Match(read, InLines(found.Start));
    }

    private string Read()
    {
        if (text is not null && !text.Contains("\r\n", StringComparison.Ordinal))
        {
            return text;
        }
        TextSearch.Lines read = text is { } whole ? TextSearch.Lines.Of(whole) : TextSearch.Lines.Of(snapshot ?? TextSnapshot.Empty);
        try
        {
            ReadOnlySpan<int> left = read.Returns;
            returns = new int[left.Length];
            for (int i = 0; i < left.Length; i++)
            {
                returns[i] = left[i] + i;
            }
            return new string(read.Text);
        }
        finally
        {
            TextSearch.Lines.Keep(read);
        }
    }

    private static int[] Lones(string text)
    {
        List<int> found = [];
        for (int at = text.IndexOf('\n', StringComparison.Ordinal); at >= 0; at = text.IndexOf('\n', at + 1))
        {
            if (at == 0 || text[at - 1] != '\r')
            {
                found.Add(at);
            }
        }
        return [.. found];
    }
}

/// <summary>A regex's replacement read as <see cref="Match.Result"/> reads it once its escapes are put in (\n, \t and \\,
/// <see cref="Unescaped"/>), and what it makes of each match: runs of its own characters, and what each '$' stands for,
/// a group ($1, ${name}, $&amp; the match, $+ the last), the text before or after the match ($`, $') or the whole text
/// ($_), each a slice of the text read as lines, so a match's replacement is measured before it is made and made in one
/// copy. In a text of "\r\n" breaks, each '\n' it makes after no '\r' is written as "\r\n", the file's own.</summary>
internal sealed class ReplacementText
{
    private static readonly Regex WordCharacter = new(@"[\w\u200C\u200D]");

    private readonly FoundText found;
    private readonly Part[] parts;
    private readonly bool crlf;

    /// <summary>Whether a part takes a group a match must be found again for: any but the match itself.</summary>
    private readonly bool groups;

    /// <summary>Whether a part takes from the text: any but the replacement's own characters.</summary>
    private readonly bool sliced;

    /// <summary>What every match is replaced with alike, for a replacement that takes nothing from the text.</summary>
    private readonly string? alike;

    public ReplacementText(FoundText found, string replacement, bool crlf)
    {
        replacement = Unescaped(replacement);
        // .NET reads it first, so one it refuses (a group's number past int.MaxValue) throws as Match.Result does.
        _ = found.Regex.Replace(string.Empty, replacement, 0);
        this.found = found;
        this.crlf = crlf;
        parts = Read(replacement, found.Regex);
        groups = parts.Any(p => p is { Kind: Kind.Group, Group: > 0 });
        sliced = parts.Any(p => p.Kind != Kind.Own);
        alike = sliced ? null : Make(0, default);
    }

    private enum Kind
    {
        Own,
        Group,
        Before,
        After,
        Whole,
    }

    /// <summary>A run of the replacement's own characters (<see cref="Own"/>), or what a '$' stands for.</summary>
    private readonly record struct Part(Kind Kind, int Group, string Own);

    /// <summary>How long match <paramref name="index"/>'s replacement is, found at <paramref name="match"/> in the text
    /// itself, its slices counted, never copied.</summary>
    public long Length(int index, TextRange match)
    {
        if (alike is not null)
        {
            return alike.Length;
        }
        (Match? again, int start, int end) = Place(index, match);
        return Measure(again, start, end);
    }

    /// <summary>Match <paramref name="index"/>'s replacement, found at <paramref name="match"/> in the text itself.</summary>
    public string Make(int index, TextRange match)
    {
        if (alike is not null)
        {
            return alike;
        }
        (Match? again, int start, int end) = Place(index, match);
        return string.Create(checked((int)Measure(again, start, end)), (this, again, start, end),
            static (into, made) => made.Item1.Write(into, made.again, made.start, made.end));
    }

    /// <summary>A match found again for its groups, when a part takes one, and where it stands in the lines.</summary>
    private (Match? Again, int Start, int End) Place(int index, TextRange match) => !sliced ? (null, 0, 0)
        : (groups ? found.Match(index, match) : null, found.InLines(match.Start), found.InLines(match.End));

    private long Measure(Match? again, int start, int end)
    {
        long length = 0;
        char last = '\0';
        foreach (Part part in parts)
        {
            ReadOnlySpan<char> piece = Piece(part, again, start, end, out int at);
            if (piece.IsEmpty)
            {
                continue;
            }
            length += piece.Length;
            if (crlf)
            {
                length += at < 0 ? Lone(piece, last) : (piece[0] == '\n' && last != '\r' ? 1 : 0) + found.Lone(at + 1, at + piece.Length);
                last = piece[^1];
            }
        }
        return length;
    }

    private void Write(Span<char> into, Match? again, int start, int end)
    {
        int written = 0;
        char last = '\0';
        foreach (Part part in parts)
        {
            ReadOnlySpan<char> piece = Piece(part, again, start, end, out _);
            if (piece.IsEmpty)
            {
                continue;
            }
            int at = 0;
            while (crlf && piece[at..].IndexOf('\n') is var next and >= 0)
            {
                piece.Slice(at, next).CopyTo(into[written..]);
                written += next;
                if ((at + next > 0 ? piece[at + next - 1] : last) != '\r')
                {
                    into[written++] = '\r';
                }
                into[written++] = '\n';
                at += next + 1;
            }
            piece[at..].CopyTo(into[written..]);
            written += piece.Length - at;
            last = piece[^1];
        }
    }

    /// <summary>What a part makes of a match from <paramref name="start"/> to <paramref name="end"/> of the lines, and
    /// where in them it stands (-1 for the replacement's own characters).</summary>
    private ReadOnlySpan<char> Piece(Part part, Match? again, int start, int end, out int at)
    {
        switch (part.Kind)
        {
            case Kind.Own:
                at = -1;
                return part.Own;
            case Kind.Whole:
                at = 0;
                return found.Lines;
            case Kind.Before:
                at = 0;
                return found.Lines.AsSpan(0, start);
            case Kind.After:
                at = end;
                return found.Lines.AsSpan(end);
            case Kind.Group when part.Group == 0:
                at = start;
                return found.Lines.AsSpan(start, end - start);
            default:
                Group group = again!.Groups[part.Group];
                at = group.Index;
                return group.Success ? group.ValueSpan : [];
        }
    }

    /// <summary>How many '\n's of the replacement's own characters stand after no '\r', <paramref name="last"/> the
    /// character before them.</summary>
    private static int Lone(ReadOnlySpan<char> own, char last)
    {
        int count = 0;
        for (int i = 0; i < own.Length; i++)
        {
            if (own[i] == '\n' && (i > 0 ? own[i - 1] : last) != '\r')
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>A regex's replacement with the escapes it reads put in, as .NET's own syntax does not: \n a line break, \t a
    /// tab and \\ a backslash; any other backslash stays as written, as does every '$'.</summary>
    public static string Unescaped(string replacement)
    {
        if (!replacement.Contains('\\', StringComparison.Ordinal))
        {
            return replacement;
        }
        StringBuilder made = new(replacement.Length);
        for (int i = 0; i < replacement.Length; i++)
        {
            char c = replacement[i];
            if (c == '\\' && i + 1 < replacement.Length && replacement[i + 1] is 'n' or 't' or '\\')
            {
                made.Append(replacement[++i] switch { 'n' => '\n', 't' => '\t', _ => '\\' });
                continue;
            }
            made.Append(c);
        }
        return made.ToString();
    }

    /// <summary>The replacement's parts, each '$' read as .NET reads it: a group by a number or name the regex has
    /// (${...} braced), $$, $&amp;, $`, $', $+ or $_, else the '$' is its own character.</summary>
    private static Part[] Read(string replacement, Regex regex)
    {
        int[] numbers = regex.GetGroupNumbers();
        List<Part> parts = [];
        StringBuilder own = new();
        int i = 0;
        while (i < replacement.Length)
        {
            char c = replacement[i++];
            if (c != '$')
            {
                own.Append(c);
                continue;
            }
            (Part? part, int after) = Dollar(replacement, i, regex, numbers);
            if (part is not { } read)
            {
                own.Append('$');
                // $$ is one '$'; a '$' that stands for nothing is its own, and what follows it is read on.
                i = after;
                continue;
            }
            if (own.Length > 0)
            {
                parts.Add(new Part(Kind.Own, 0, own.ToString()));
                own.Clear();
            }
            parts.Add(read);
            i = after;
        }
        if (own.Length > 0)
        {
            parts.Add(new Part(Kind.Own, 0, own.ToString()));
        }
        return [.. parts];
    }

    /// <summary>What the '$' before <paramref name="at"/> stands for and where the replacement goes on: null for its own
    /// character, going on at <paramref name="at"/> (past the second '$' of $$).</summary>
    private static (Part? Part, int After) Dollar(string replacement, int at, Regex regex, int[] numbers)
    {
        if (at == replacement.Length)
        {
            return (null, at);
        }
        int i = at;
        char c = replacement[i];
        bool braced = c == '{' && i + 1 < replacement.Length;
        if (braced)
        {
            c = replacement[++i];
        }
        if (char.IsAsciiDigit(c))
        {
            int number = 0;
            while (i < replacement.Length && char.IsAsciiDigit(replacement[i]))
            {
                number = checked((number * 10) + (replacement[i++] - '0'));
            }
            if ((!braced || (i < replacement.Length && replacement[i++] == '}')) && numbers.Contains(number))
            {
                return (new Part(Kind.Group, number, string.Empty), i);
            }
            return (null, at);
        }
        if (braced)
        {
            int start = i;
            while (i < replacement.Length && WordCharacter.IsMatch(replacement.AsSpan(i, 1)))
            {
                i++;
            }
            string name = replacement[start..i];
            if (name.Length > 0 && i < replacement.Length && replacement[i++] == '}' && regex.GroupNumberFromName(name) is var number and >= 0)
            {
                return (new Part(Kind.Group, number, string.Empty), i);
            }
            return (null, at);
        }
        Part? read = c switch
        {
            '&' => new Part(Kind.Group, 0, string.Empty),
            '`' => new Part(Kind.Before, 0, string.Empty),
            '\'' => new Part(Kind.After, 0, string.Empty),
            '+' => new Part(Kind.Group, numbers.Max(), string.Empty),
            '_' => new Part(Kind.Whole, 0, string.Empty),
            _ => null,
        };
        return (read, read is null ? (c == '$' ? at + 1 : at) : at + 1);
    }
}

/// <summary>A look at a file's bytes, before it is read as text, for what every match of a query holds in a row: its
/// text, or each run of plain characters along a regex (<see cref="Literals"/>), cut at line breaks, which a text's reading
/// changes. Bytes the editor reads as UTF-8 lacking one hold no match and need no decoding. Matching case, a run's own UTF-8
/// bytes are looked for, and ignoring case an ASCII run's bytes, each letter in either case (<see cref="CaselessBytes"/>),
/// since a UTF-8 file's ASCII characters are its ASCII bytes; but the Kelvin sign, which the query's regex ignoring case
/// takes for a k, and a run that is not ASCII, are looked for in the bytes' characters, as that regex reads them. Shared
/// by a search's workers: each keeps its own buffer of characters.</summary>
public sealed class MatchFilter
{
    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    /// <summary>The one character but ASCII's own that a regex ignoring case takes for an ASCII letter (k).</summary>
    private static ReadOnlySpan<byte> KelvinSign => [0xE2, 0x84, 0xAA];

    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    /// <summary>The runs every match holds: those looked for in the bytes first, the longest first.</summary>
    private readonly Run[] runs;

    private MatchFilter(Run[] runs)
    {
        this.runs = runs;
        AsksSummaries = runs.Any(run => run.Bytes is { Length: >= 3 });
    }

    /// <summary>Whether a file's summary can say it holds no match (<see cref="MayHold"/>): some run is looked for in its
    /// bytes, three or more of them; else no summary is worth asking the system a file's stamp for.</summary>
    public bool AsksSummaries { get; }

    /// <summary>A run looked for: its UTF-8 (its letters lowered, case ignored), null where it is looked for in characters
    /// alone (not ASCII, case ignored); the regex that finds it ignoring case; and whether it holds a k, which a Kelvin
    /// sign may stand for.</summary>
    private sealed record Run(byte[]? Bytes, Regex? IgnoringCase, bool Kelvin, int Length);

    /// <summary>The filter for a query; null when its matches hold no run of characters to look for.</summary>
    public static MatchFilter? For(SearchQuery query)
    {
        if (query.IsEmpty || (query.Regex ? Literals(query.Text) : [query.Text]) is not { } held)
        {
            return null;
        }
        List<Run> runs = [];
        // A replacement character stands in a text for bytes that are not UTF-8, which hold no such run.
        foreach (string part in held.SelectMany(run => run.Split(['\r', '\n'])).Where(part => part.Length > 0 && !part.Contains('\uFFFD', StringComparison.Ordinal)).Distinct(StringComparer.Ordinal))
        {
            if (!query.MatchCase)
            {
                bool ascii = Ascii.IsValid(part);
                runs.Add(new Run(ascii ? CaselessBytes.Lowered(Encoding.ASCII.GetBytes(part)) : null,
                    new Regex(Regex.Escape(part), RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Regex.InfiniteMatchTimeout),
                    ascii && part.AsSpan().IndexOfAny('k', 'K') >= 0, part.Length));
                continue;
            }
            try
            {
                runs.Add(new Run(StrictUtf8.GetBytes(part), null, false, part.Length));
            }
            catch (EncoderFallbackException)
            {
                // Half of a surrogate pair is in no UTF-8.
            }
        }
        return runs.Count == 0 ? null : new MatchFilter([.. runs.OrderBy(run => run.Bytes is null).ThenByDescending(run => run.Length)]);
    }

    /// <summary>Whether a file of these bytes may hold a match, read as <see cref="FileText.FromBytes"/> reads it with
    /// no encoding chosen: false only for UTF-8 lacking a run (after a UTF-8 BOM, or with none and every byte UTF-8) and
    /// for binary bytes, which are passed over anyway. A UTF-16 file, or 8-bit text, always may. Bytes read as characters
    /// go into <paramref name="chars"/>, grown as they need, the caller's for its next file.</summary>
    public bool MayMatch(ReadOnlySpan<byte> file, ref char[] chars)
    {
        if (file.StartsWith(Utf8Bom))
        {
            return Holds(file[Utf8Bom.Length..], strict: false, ref chars) ?? true;
        }
        if (FileText.Bom(file) is not null)
        {
            return true;
        }
        return Holds(file, strict: true, ref chars) ?? !FileText.LooksBinary(file);
    }

    /// <summary>Whether a file a summary was made of may hold a match of a query (<see cref="FileSummary"/>), its filter
    /// <paramref name="filter"/> (null where its matches hold no run to look for): false for a binary file, which no query
    /// matches, and where the filter's <see cref="MayHold(FileSummary)"/> is, so the file is passed over unread as it would
    /// be read and passed over.</summary>
    public static bool MayHold(MatchFilter? filter, FileSummary summary) => !summary.Binary && (filter?.MayHold(summary) ?? true);

    /// <summary>Whether a file a summary was made of may hold a match (<see cref="FileSummary"/>): false only for binary
    /// bytes and where <see cref="MayMatch"/> would find a run of bytes missing from its bytes, with no Kelvin sign
    /// standing for a k of it, so the file is passed over unread as it would be read and passed over.</summary>
    public bool MayHold(FileSummary summary)
    {
        if (summary.Binary)
        {
            return false;
        }
        if (!summary.Utf8)
        {
            return true;
        }
        foreach (Run run in runs)
        {
            if (run.Bytes is { } bytes && !summary.MayHold(bytes) && !(run.Kelvin && summary.Kelvin))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether UTF-8 holds every run; null when, <paramref name="strict"/>, not every byte is UTF-8 (else a byte
    /// that is not reads as a replacement character).</summary>
    private bool? Holds(ReadOnlySpan<byte> utf8, bool strict, ref char[] chars)
    {
        int written = -1;
        foreach (Run run in runs)
        {
            if (run.Bytes is { } bytes)
            {
                if ((run.IgnoringCase is null ? utf8.IndexOf(bytes) : CaselessBytes.IndexOf(utf8, bytes)) >= 0)
                {
                    continue;
                }
                if (!run.Kelvin || utf8.IndexOf(KelvinSign) < 0)
                {
                    return !strict || Utf8.IsValid(utf8) ? false : null;
                }
            }
            if (written < 0)
            {
                if (chars.Length < utf8.Length)
                {
                    chars = new char[Math.Max(utf8.Length, chars.Length * 2)];
                }
                // UTF-8 makes no more characters than it has bytes.
                if (Utf8.ToUtf16(utf8, chars, out _, out written, replaceInvalidSequences: !strict) != OperationStatus.Done)
                {
                    return null;
                }
            }
            if (!run.IgnoringCase!.IsMatch(chars.AsSpan(0, written)))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The runs of characters that every match of a regex holds in a row, read along its top level: its plain
    /// characters and escaped punctuation, but for one a quantifier can make absent or repeat apart (a + ends the run after
    /// it); a group, a class, an anchor or another escape ends a run. Null when it has none, or reads as nothing looked into
    /// here: an alternation at the top, inline options, a comment, a class taken from a class, an escape of a character by
    /// its code (\x41), a property, a reference.</summary>
    private static List<string>? Literals(string pattern)
    {
        if (pattern.Contains("(?#", StringComparison.Ordinal))
        {
            return null;
        }
        List<string> runs = [];
        StringBuilder held = new();
        int i = 0;
        while (i < pattern.Length)
        {
            char c = pattern[i];
            switch (c)
            {
                case '|':
                    return null;
                case '(':
                    if (i + 2 < pattern.Length && pattern[i + 1] == '?' && "imnsx-".Contains(pattern[i + 2], StringComparison.Ordinal))
                    {
                        return null;
                    }
                    End();
                    i = AfterGroup(pattern, i);
                    if (i < 0)
                    {
                        return null;
                    }
                    i = AfterQuantifier(pattern, i);
                    continue;
                case '[':
                    End();
                    i = AfterClass(pattern, i);
                    if (i < 0)
                    {
                        return null;
                    }
                    i = AfterQuantifier(pattern, i);
                    continue;
                case '\\' when i + 1 < pattern.Length && !char.IsAscii(pattern[i + 1]):
                    return null;
                case '\\' when i + 1 < pattern.Length && (char.IsAsciiLetterOrDigit(pattern[i + 1]) || pattern[i + 1] == '_'):
                    if (!"dDwWsSbBAzZGtnrfvea".Contains(pattern[i + 1], StringComparison.Ordinal))
                    {
                        return null;
                    }
                    End();
                    i = AfterQuantifier(pattern, i + 2);
                    continue;
                case '\\' when i + 1 < pattern.Length:
                    c = pattern[i + 1];
                    i += 2;
                    break;
                case '\\':
                    return null;
                case '.' or '^' or '$' or '*' or '+' or '?' or '{' or ')' or ']' or '}':
                    End();
                    i = AfterQuantifier(pattern, i + 1);
                    continue;
                default:
                    i++;
                    break;
            }
            // A plain character: absent or apart under *, ? or a count, there under +, which the run ends after.
            int after = AfterQuantifier(pattern, i);
            if (c is '\r' or '\n' || (after > i && pattern[i] != '+'))
            {
                End();
            }
            else
            {
                held.Append(c);
                if (after > i)
                {
                    End();
                }
            }
            i = after;
        }
        End();
        return runs.Count > 0 ? runs : null;

        void End()
        {
            // Half of a surrogate pair a quantifier took from the other is no part of the run.
            int start = held.Length > 0 && char.IsLowSurrogate(held[0]) ? 1 : 0;
            int length = held.Length - start - (held.Length > start && char.IsHighSurrogate(held[^1]) ? 1 : 0);
            if (length > 0)
            {
                runs.Add(held.ToString(start, length));
            }
            held.Clear();
        }
    }

    /// <summary>Where a group opening at <paramref name="at"/> ends, past its ')'; -1 when it never does.</summary>
    private static int AfterGroup(string pattern, int at)
    {
        int depth = 0;
        for (int i = at; i < pattern.Length; i++)
        {
            switch (pattern[i])
            {
                case '\\':
                    i++;
                    break;
                case '[':
                    i = AfterClass(pattern, i);
                    if (i < 0)
                    {
                        return -1;
                    }
                    i--;
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    if (--depth == 0)
                    {
                        return i + 1;
                    }
                    break;
            }
        }
        return -1;
    }

    /// <summary>Where a class opening at <paramref name="at"/> ends, past its ']' (one first in it is its own); -1 when it
    /// never does or takes a class from itself ("-[").</summary>
    private static int AfterClass(string pattern, int at)
    {
        int i = at + 1;
        if (i < pattern.Length && pattern[i] == '^')
        {
            i++;
        }
        if (i < pattern.Length && pattern[i] == ']')
        {
            i++;
        }
        for (; i < pattern.Length; i++)
        {
            switch (pattern[i])
            {
                case '\\':
                    i++;
                    break;
                case '[' when pattern[i - 1] == '-':
                    return -1;
                case ']':
                    return i + 1;
            }
        }
        return -1;
    }

    /// <summary>Past a quantifier at <paramref name="at"/> (*, +, ?, or a count as .NET reads one: {2}, {2,}, {2,5}) and
    /// the ? that makes it lazy; <paramref name="at"/> itself when there is none.</summary>
    private static int AfterQuantifier(string pattern, int at)
    {
        if (at >= pattern.Length)
        {
            return at;
        }
        int i = at;
        if (pattern[i] is '*' or '+' or '?')
        {
            i++;
        }
        else if (pattern[i] == '{')
        {
            int j = Digits(pattern, i + 1);
            if (j == i + 1 || j >= pattern.Length)
            {
                return at;
            }
            if (pattern[j] == ',')
            {
                j = Digits(pattern, j + 1);
            }
            if (j >= pattern.Length || pattern[j] != '}')
            {
                return at;
            }
            i = j + 1;
        }
        else
        {
            return at;
        }
        return i < pattern.Length && pattern[i] == '?' ? i + 1 : i;

        static int Digits(string pattern, int from)
        {
            while (from < pattern.Length && char.IsAsciiDigit(pattern[from]))
            {
                from++;
            }
            return from;
        }
    }
}

/// <summary>Every match (sorted), whether there were more than were kept, and a problem with the
/// query itself (a regex that does not parse) if there was one; and what each match is replaced with.</summary>
public sealed record SearchResult(IReadOnlyList<TextRange> Matches, bool Truncated, Words? Problem)
{
    public static readonly SearchResult None = new([], false, null);

    /// <summary>Whether a regex ran past its time and the search stopped, its matches only those found before.</summary>
    public bool Stopped { get; private init; }

    internal static SearchResult TimedOut(SearchResult kept, FoundText? found, bool crlf) =>
        kept with { Truncated = true, Problem = TextSearch.RegexStopped, Found = found, Crlf = crlf, Stopped = true };

    /// <summary>Where a regex's matches were found, each found again there for its groups; null for plain text, which is
    /// replaced as typed.</summary>
    internal FoundText? Found { get; init; }

    /// <summary>Whether the text's breaks are "\r\n", as a break a group carries over is then written.</summary>
    internal bool Crlf { get; init; }

    /// <summary>The length of the text searched.</summary>
    public int TextLength { get; init; }

    /// <summary>How many of the whole text's matches come before the first of these (a search kept about a place past its
    /// limit, <see cref="Within"/>), each replaced as it is among them all.</summary>
    public int Before { get; internal init; }

    /// <summary>The matches wholly inside a stretch of the text searched (Find's In Selection), each replaced as it is
    /// among the whole text's; more past them only where the last kept was inside it.</summary>
    public SearchResult Within(TextRange scope)
    {
        // Matches never overlap, so their ends rise with their starts.
        int first = Sorted.FirstAtOrAfter(Matches, static match => match.Start, scope.Start);
        int past = Math.Max(first, Sorted.FirstAfter(Matches, static match => match.End, scope.End));
        bool more = Stopped || (Truncated && past == Matches.Count);
        return this with { Matches = [.. Matches.Skip(first).Take(past - first)], Before = Before + first, Truncated = more };
    }

    /// <summary>The longest text, in characters, that replacing every match makes of a shorter one: past it a replacement
    /// is refused before any of it is made (a regex's $_ is the whole text again for each match).</summary>
    public const long MostReplaced = 100_000_000;

    /// <summary>What match <paramref name="index"/> is replaced with: the replacement as typed, or for a regex with its
    /// groups ($1, ${name}) filled in from that match where it stood, its lookarounds, anchors and \b as they held.</summary>
    public string Replacement(int index, string replacement) =>
        Found is null ? Plain(replacement) : new ReplacementText(Found, replacement, Crlf).Make(Before + index, Matches[index]);

    /// <summary>A plain text's replacement as written, each line break in it the text's own.</summary>
    private string Plain(string replacement) => Crlf ? LineEndings.In(replacement, "\r\n") : replacement;

    /// <summary>How long the text searched would be with every match replaced, worked out from the matches and what the
    /// replacement takes of the text for each, none of it made.</summary>
    public long ReplacedLength(string replacement)
    {
        long length = TextLength;
        ReplacementText? replacing = Found is null ? null : new(Found, replacement, Crlf);
        string plain = Plain(replacement);
        for (int i = 0; i < Matches.Count; i++)
        {
            TextRange match = Matches[i];
            length += (replacing?.Length(Before + i, match) ?? plain.Length) - match.Length;
        }
        return length;
    }

    /// <summary>Whether replacing every match would make the text longer than <see cref="MostReplaced"/> and than it
    /// was (<see cref="ReplacedLength"/>).</summary>
    public bool TooLong(long replaced) => replaced > Math.Max(MostReplaced, TextLength);

    /// <summary>Every match's replacement, as edits of the text searched.</summary>
    public IReadOnlyList<TextEdit> Replacements(string replacement)
    {
        ReplacementText? replacing = Found is null ? null : new(Found, replacement, Crlf);
        string plain = Plain(replacement);
        TextEdit[] edits = new TextEdit[Matches.Count];
        for (int i = 0; i < edits.Length; i++)
        {
            TextRange match = Matches[i];
            edits[i] = new TextEdit(match.Start, match.Length, replacing?.Make(Before + i, match) ?? plain);
        }
        return edits;
    }

    /// <summary>The first match at or after <paramref name="offset"/>, wrapping to the first.</summary>
    public int NextFrom(int offset)
    {
        for (int i = 0; i < Matches.Count; i++)
        {
            if (Matches[i].Start >= offset)
            {
                return i;
            }
        }
        return Matches.Count > 0 ? 0 : -1;
    }

    /// <summary>The last match before <paramref name="offset"/>, wrapping to the last.</summary>
    public int PreviousFrom(int offset)
    {
        for (int i = Matches.Count - 1; i >= 0; i--)
        {
            if (Matches[i].Start < offset)
            {
                return i;
            }
        }
        return Matches.Count - 1;
    }
}
