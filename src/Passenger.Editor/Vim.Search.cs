using System.Globalization;
using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>What only the editor's host can do for Vim mode: save, close or open a file, or step through the IDE's places.</summary>
public enum VimRequestKind
{
    Save,
    SaveAll,
    Close,
    SaveAndClose,
    Open,
    Older,
    Newer,

    /// <summary>= : the lines named laid out as the language's Reformat Code lays them out.</summary>
    Reformat,

    /// <summary>:action: one of the IDE's actions run, by its id or title (<see cref="VimRequest.Path"/>).</summary>
    Action,

    /// <summary>:bufdo: the command line (<see cref="VimRequest.Path"/>) run in each open file in turn.</summary>
    EachFile,

    /// <summary>:windo: the command line run in each editor shown, split by split.</summary>
    EachEditor,

    /// <summary>:argdo: the command line run in each file open, in the order their tabs stand.</summary>
    EachTab,

    /// <summary>:cdo: the command line run at each place the IDE's list of places holds (Vim's quickfix list).</summary>
    EachPlace,

    /// <summary>:cfdo: the command line run in each file of the IDE's list of places, at its first place there.</summary>
    EachPlaceFile,

    /// <summary>A command line of several commands joined by '|', run in turn in the file shown as one change.</summary>
    Commands,

    /// <summary>:set of number or relativenumber: the line numbers its options now say (<see cref="VimOptions.Numbers"/>)
    /// put in force as the host's setting.</summary>
    LineNumbers,

    /// <summary>Insert mode's CTRL-N and CTRL-P: the code's list of choices opened, or its next (a positive count) or
    /// previous choice taken while it is open.</summary>
    Complete,
}

/// <summary>A request of the host: what to do, the file to open (or the action to run), and how many steps.</summary>
public sealed record VimRequest(VimRequestKind Kind, string? Path = null, int Count = 1)
{
    /// <summary>The lines = names, first and last (from zero), each stretch apart, in order.</summary>
    public IReadOnlyList<(int First, int Last)> Lines { get; init; } = [];

    /// <summary>For =, the display column each caret keeps once its lines are laid out (<see cref="Vim.AtColumn"/>),
    /// one per caret in order.</summary>
    public IReadOnlyList<int> Columns { get; init; } = [];
}

/// <summary>The command line (: / ?) typed in the status bar's place, searching with / ? n N * #, marks set by m and gone
/// to by ' and `, and the jumps that leave a place for '' and the IDE's Back.</summary>
public sealed partial class Vim
{
    /// <summary>The motions that jump: the place they leave is the mark ' and goes behind in the host's places.</summary>
    private static readonly HashSet<string> Jumping = ["G", "gg", "%", "(", ")", "{", "}", "[[", "]]", "[]", "][", "[(", "])", "[{", "]}", "n", "N", "*", "#", "g*", "g#", "H", "M", "L", "'", "`"];

    /// <summary>The command line under way: its prompt (: / ?), what is typed, the keys of the command it ends (a count,
    /// an operator) and the history entry Up and Down show.</summary>
    private (char Prompt, StringBuilder Text, List<string> Keys, int Back)? commandLine;

    private readonly List<string> commandHistory = [];

    private readonly List<string> searchHistory = [];

    /// <summary>A search's matches kept for its text, so n after n searches it once.</summary>
    private (TextSnapshot Text, string Regex, bool MatchCase, IReadOnlyList<TextRange> Matches)? found;

    /// <summary>The command line as the status bar shows it (":s/a/b", "/foo"); null while none is open.</summary>
    public string? CommandLine => commandLine is { } line ? line.Prompt + line.Text.ToString() : null;

    private VimOptions Options => Registers.Options;

    /// <summary>Whether keys typed so far may take a search as their motion (nothing, a count, a register, an operator),
    /// or for : a count alone.</summary>
    private static bool TakesCommandLine(List<string> keys, bool search)
    {
        int i = 0;
        while (i < keys.Count && keys[i].Length == 1 && char.IsAsciiDigit(keys[i][0]))
        {
            i++;
        }
        if (!search)
        {
            return i == keys.Count;
        }
        if (i + 1 < keys.Count && keys[i] == "\"")
        {
            i += 2;
        }
        while (i < keys.Count && keys[i].Length == 1 && char.IsAsciiDigit(keys[i][0]))
        {
            i++;
        }
        if (i < keys.Count && keys[i] is "d" or "c" or "y" or "<" or ">" or "=")
        {
            i++;
        }
        else if (i + 1 < keys.Count && keys[i] == "g" && keys[i + 1] is "~" or "u" or "U" or "q" or "w")
        {
            i += 2;
        }
        while (i < keys.Count && keys[i].Length == 1 && char.IsAsciiDigit(keys[i][0]))
        {
            i++;
        }
        return i == keys.Count;
    }

    /// <summary>Opens the command line, the keys typed before it kept for the command it ends; : after a count names the
    /// lines from the caret's (.,.+2), in visual mode the stretch's ('&lt;,'&gt;).</summary>
    private VimResult OpenCommandLine(char prompt, string start)
    {
        List<string> keys = [.. pending];
        pending.Clear();
        int count = prompt == ':' && keys.Count > 0 ? int.Parse(string.Concat(keys), System.Globalization.CultureInfo.InvariantCulture) : 0;
        string text = count > 1 ? string.Create(CultureInfo.InvariantCulture, $".,.+{count - 1}") : count == 1 ? "." : start;
        commandLine = (prompt, new StringBuilder(text), prompt == ':' ? [] : keys, 0);
        return VimResult.Held;
    }

    private VimResult PressCommandLine([IdentifierOf(typeof(VimKeys))] string key, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        (char prompt, StringBuilder typed, List<string> keys, int back) = commandLine!.Value;
        List<string> history = prompt == ':' ? commandHistory : searchHistory;
        switch (key)
        {
            case VimKeys.Escape:
                commandLine = null;
                return VimResult.Held;
            case VimKeys.Backspace when typed.Length == 0:
                commandLine = null;
                return VimResult.Held;
            case VimKeys.Backspace:
                typed.Length -= typed.Length > 1 && char.IsLowSurrogate(typed[^1]) ? 2 : 1;
                return VimResult.Held;
            case VimKeys.CtrlU:
                typed.Clear();
                return VimResult.Held;
            case VimKeys.CtrlW:
                typed.Length = WordStartBefore(typed);
                return VimResult.Held;
            case VimKeys.Up or VimKeys.Down:
                int at = Math.Clamp(back + (key == VimKeys.Up ? 1 : -1), 0, history.Count);
                typed.Clear().Append(at == 0 ? string.Empty : history[^at]);
                commandLine = (prompt, typed, keys, at);
                return VimResult.Held;
            case VimKeys.Enter:
                commandLine = null;
                string line = typed.ToString();
                if (line.Length > 0 && (history.Count == 0 || history[^1] != line))
                {
                    history.Add(line);
                }
                return prompt == ':' ? Ex(line, text, selections, view) : SearchTyped(prompt, line, keys, text, selections, view);
        }
        if (VimKeys.Typed(key) is { } character)
        {
            typed.Append(character);
        }
        return VimResult.Held;
    }

    /// <summary>Where the word before the command line's end begins, which Ctrl-W takes back: the blanks before the end,
    /// then a run of one kind, a word's characters or punctuation, as Vim's word motions part them.</summary>
    private static int WordStartBefore(StringBuilder typed)
    {
        int end = typed.Length;
        while (end > 0 && VimMotions.IsBlank(typed[end - 1]))
        {
            end--;
        }
        bool word = end > 0 && WordCharacters.IsWord(typed[end - 1]);
        while (end > 0 && !VimMotions.IsBlank(typed[end - 1]) && (WordCharacters.Extends(typed[end - 1]) || WordCharacters.IsWord(typed[end - 1]) == word))
        {
            end--;
        }
        return end;
    }

    /// <summary>/ or ? ended with Enter: the pattern (the last one where none is typed) and its offset kept as the last
    /// search, then n made the motion of the keys typed before it.</summary>
    private VimResult SearchTyped(char prompt, string typed, List<string> keys, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        int split = Delimiter(typed, 0, prompt);
        string pattern = split < 0 ? typed : typed[..split];
        string offset = split < 0 ? string.Empty : typed[(split + 1)..];
        if (pattern.Length == 0)
        {
            if (Registers.LastSearch is not { } last)
            {
                return Said(VimWords.NoPreviousPattern);
            }
            pattern = last.Pattern;
        }
        Registers.LastSearch = new VimSearch(pattern, prompt == '?', offset);
        pending.Clear();
        pending.AddRange(keys);
        return IsVisual(Mode) ? PressVisual("n", text, shownVisual ?? selections, view) : Take("n", text, selections, view);
    }

    /// <summary>Where an unescaped <paramref name="delimiter"/> stands from <paramref name="from"/>, -1 where none does.</summary>
    private static int Delimiter(string text, int from, char delimiter)
    {
        bool inBrackets = false;
        for (int i = from; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\')
            {
                i++;
                continue;
            }
            if (c == '[')
            {
                inBrackets = text.IndexOf(']', i + 1) > i;
            }
            else if (c == ']')
            {
                inBrackets = false;
            }
            else if (c == delimiter && !inBrackets)
            {
                return i;
            }
        }
        return -1;
    }

    private static VimResult Said(Words message, bool error = true) => new(true) { Message = message, MessageIsError = error };

    /// <summary>The query the editor's own find takes for a Vim pattern, case as the options and the pattern say; null
    /// with why where it can't be read.</summary>
    private SearchQuery? QueryOf(string pattern, out Words? problem, bool smartCase = true)
    {
        VimPattern read = VimPatterns.Translate(pattern, Options.IgnoreCase, smartCase && Options.SmartCase);
        problem = read.Problem;
        return problem is null ? new SearchQuery(read.Regex, read.MatchCase, WholeWords: false, Regex: true) : null;
    }

    /// <summary>Every match of a query in the text, by the editor's own find, kept while the text and query stand.</summary>
    private IReadOnlyList<TextRange>? Matches(TextSnapshot text, SearchQuery query, out Words? problem)
    {
        problem = null;
        if (found is { } kept && ReferenceEquals(kept.Text, text) && kept.Regex == query.Text && kept.MatchCase == query.MatchCase)
        {
            return kept.Matches;
        }
        SearchResult result = TextSearch.FindAll(text, query, TextSearch.AtOnce, int.MaxValue);
        if (result.Problem is { } why)
        {
            problem = why;
            return null;
        }
        found = (text, query.Text, query.MatchCase, result.Matches);
        return result.Matches;
    }

    /// <summary>n and N (and / and ? through them): the <paramref name="n"/>th match from the caret in the last search's
    /// direction (the other for N), wrapping past the text's end where wrapscan allows, its offset applied; from a closed
    /// fold, from its end going forward and its start going back, so no match in it is found first.</summary>
    private VimTarget? SearchTarget(TextSnapshot text, int caret, int n, bool reverse)
    {
        searchSaid = null;
        if (Registers.LastSearch is not { } last)
        {
            searchSaid = (VimWords.NoPreviousPattern, true);
            return null;
        }
        if (QueryOf(last.Pattern, out Words? problem) is not { } query || Matches(text, query, out problem) is not { } matches)
        {
            searchSaid = (problem ?? VimWords.PatternUnread, true);
            return null;
        }
        if (matches.Count == 0)
        {
            searchSaid = (VimWords.PatternNotFound(last.Pattern), true);
            return null;
        }
        bool back = last.Back != reverse;
        (char kind, int by) = OffsetOf(last.Offset);
        caret = VimMotions.OutOfFold(text, caret, forward: !back, folded);
        int at = kind == 'e' ? caret - by : caret;
        int index = -1;
        // Past the first match the steps go round the matches, so a count of millions takes no more than one round.
        int steps = Options.WrapScan ? 1 + (int)((n - 1L) % matches.Count) : Math.Min(n, matches.Count + 1);
        for (int i = 0; i < steps; i++)
        {
            int from = index < 0 ? at : (kind == 'e' ? Math.Max(matches[index].Start, matches[index].End - 1) : matches[index].Start);
            int next = back ? LastBefore(matches, from, kind == 'e') : FirstAfter(matches, from, kind == 'e');
            if (next < 0)
            {
                if (!Options.WrapScan)
                {
                    searchSaid = (back ? VimWords.SearchHitTopUnmatched(last.Pattern) : VimWords.SearchHitBottomUnmatched(last.Pattern), true);
                    return null;
                }
                next = back ? matches.Count - 1 : 0;
                searchSaid = (back ? VimWords.SearchWrappedToBottom : VimWords.SearchWrappedToTop, false);
            }
            index = next;
        }
        TextRange match = matches[index];
        return kind switch
        {
            'e' => new VimTarget(Math.Clamp(Math.Max(match.Start, match.End - 1) + by, 0, text.Length), VimMotionKind.Inclusive),
            's' => new VimTarget(Math.Clamp(match.Start + by, 0, text.Length), VimMotionKind.Exclusive),
            'l' => VimMotions.LinesAway(text, match.Start, by, breakEnds) is { } line ? new VimTarget(text.GetLineStart(line), VimMotionKind.Linewise) : new VimTarget(match.Start, VimMotionKind.Linewise),
            _ => new VimTarget(match.Start, VimMotionKind.Exclusive),
        };
    }

    /// <summary>A search's offset: e and s (or b) with what they add, a number of lines (l), or none.</summary>
    private static (char Kind, int By) OffsetOf(string offset)
    {
        if (offset.Length == 0)
        {
            return ('\0', 0);
        }
        char kind = offset[0] is 'e' or 's' or 'b' ? (offset[0] == 'b' ? 's' : offset[0]) : 'l';
        string number = kind == 'l' ? offset : offset[1..];
        int by = number.Length == 0 ? 0 : number is "+" ? 1 : number is "-" ? -1 : int.TryParse(number, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int read) ? read : 0;
        return (kind, by);
    }

    /// <summary>The first match starting after an offset, or with <paramref name="byEnd"/> ending (its last character)
    /// after it; -1 with none. Matches never overlap, so their ends are in order as their starts are.</summary>
    private static int FirstAfter(IReadOnlyList<TextRange> matches, int offset, bool byEnd)
    {
        int i = byEnd ? Sorted.FirstAfter(matches, LastOf, offset) : Sorted.FirstAfter(matches, m => m.Start, offset);
        return i < matches.Count ? i : -1;
    }

    private static int LastBefore(IReadOnlyList<TextRange> matches, int offset, bool byEnd) =>
        (byEnd ? Sorted.FirstAtOrAfter(matches, LastOf, offset) : Sorted.FirstAtOrAfter(matches, m => m.Start, offset)) - 1;

    private static int LastOf(TextRange match) => Math.Max(match.Start, match.End - 1);

    /// <summary>What the last search said (a wrap, a pattern not found), for the status bar.</summary>
    private (Words Text, bool Error)? searchSaid;

    /// <summary>* and # (g* and g# without the word's edges): the keyword at or after the caret on its line searched for,
    /// forward or back, as the last search; on a line with none from the caret on, the run of other non-blanks at or
    /// after it, edges and all.</summary>
    private VimTarget? WordSearch(TextSnapshot text, int caret, int n, bool back, bool whole)
    {
        LineSpan line = VimMotions.LineOf(text, caret);
        int start = caret;
        while (start < line.End && !WordCharacters.IsWordAt(text, start))
        {
            start++;
        }
        Func<int, bool> taken = at => WordCharacters.IsWordAt(text, at);
        if (start >= line.End)
        {
            taken = at => !WordCharacters.IsWordAt(text, at) && text[WordCharacters.Base(text, at)] is not (' ' or '\t');
            whole = false;
            start = caret;
            while (start < line.End && !taken(start))
            {
                start++;
            }
            if (start >= line.End)
            {
                searchSaid = (VimWords.NoStringUnderCursor, true);
                return null;
            }
        }
        while (start > line.Start && taken(start - 1))
        {
            start--;
        }
        int end = start;
        while (end < line.End && taken(end))
        {
            end++;
        }
        string word = text.GetText(start, end - start);
        StringBuilder escaped = new();
        foreach (char c in word)
        {
            escaped.Append(c is '\\' or '/' or '.' or '*' or '$' or '^' or '~' or '[' or ']' ? "\\" + c : c.ToString());
        }
        Registers.LastSearch = new VimSearch(whole ? $"\\<{escaped}\\>" : escaped.ToString(), back);
        // * matches case as ignorecase says, never smartcase.
        bool smart = Options.SmartCase;
        Options.SmartCase = false;
        try
        {
            return SearchTarget(text, back ? start : start, n, reverse: false);
        }
        finally
        {
            Options.SmartCase = smart;
        }
    }

    /// <summary>The highlight a search asks the editor to show: its matches by the editor's own find, while hlsearch is on.</summary>
    private SearchQuery? SearchShown() =>
        Options.HighlightSearch && Registers.LastSearch is { } last && QueryOf(last.Pattern, out _) is { } query ? query : null;

    /// <summary>' and ` to a mark: its line's first non-blank, or the very place; '' and `` the place the last jump left.</summary>
    private VimTarget? MarkTarget(TextSnapshot text, string name, bool exact, IVimView view)
    {
        char mark = name is "'" or "`" ? '\'' : name[0];
        if (view.Mark(mark, text) is not { } at)
        {
            searchSaid = (view.MarkPastEnd(mark) ? VimWords.MarkInvalidLine : VimWords.MarkNotSet, true);
            // Never set, '' and `` go to the text's start, as Vim's does; taken away with its line, nowhere.
            return mark == '\'' && !jumpMarkGone ? new VimTarget(0, exact ? VimMotionKind.Exclusive : VimMotionKind.Linewise) : null;
        }
        if (mark is '<' or '>' && lastVisual is { Mode: VimMode.VisualLine })
        {
            // A stretch of whole lines begins at its first line's start and ends at its last line's end.
            LineSpan line = VimMotions.LineOf(text, at);
            at = mark == '<' ? line.Start : line.End;
        }
        return exact ? new VimTarget(Settled(text, at, breakEnds), VimMotionKind.Exclusive) : new VimTarget(VimMotions.FirstNonBlank(text, text.GetLineFromOffset(at), breakEnds), VimMotionKind.Linewise);
    }

    /// <summary>m: the mark named set at the caret; ' and ` set the place '' goes back to.</summary>
    private VimResult SetMark(Command command, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        char name = command.Argument![0];
        if (!(char.IsAsciiLetter(name) || name is '\'' or '`' or '<' or '>' or '[' or ']'))
        {
            return VimResult.Held;
        }
        if (name is '\'' or '`')
        {
            SetJumpMark(selections.Primary.Caret, text, view);
        }
        else
        {
            view.SetMark(name, selections.Primary.Caret, text);
        }
        return new VimResult(true, selections);
    }

    /// <summary>The mark ' set where a jump left, '' and `` going there again.</summary>
    private void SetJumpMark(int at, TextSnapshot text, IVimView view)
    {
        view.SetMark('\'', at, text);
        jumpMarkGone = false;
    }

    /// <summary>The mark keeping where ' stood before an operator over a jump set it afresh, till the operator's edits land
    /// (<see cref="LandJump"/>); no key names it.</summary>
    private const char JumpBefore = '\uE000';

    /// <summary>An operator over a jump sets ' where its caret stood, as the jump alone does, keeping the ' before it
    /// (<see cref="JumpBefore"/>) to stand again once the operator's edits land (<see cref="LandJump"/>).</summary>
    private void JumpedOver(Command command, TextSnapshot text, int caret, IVimView view)
    {
        if (!Jumping.Contains(command.Name))
        {
            return;
        }
        if (intoEmptied)
        {
            // On an emptied text, given its line break for the command alone, ' lands on its one line once that is the text's.
            LandAt('\'', 0, 0);
            jumpMarkGone = false;
            return;
        }
        if (!jumpMarkGone && view.Mark('\'', text) is { } before)
        {
            view.SetMark(JumpBefore, before, text);
        }
        else
        {
            view.EraseMark(JumpBefore);
        }
        SetJumpMark(caret, text, view);
        jumpLanding = caret - VimMotions.LineOf(text, caret).Start;
    }

    /// <summary>An operator over a jump landed: where it left the caret on the ' it set (on an empty line, only from its
    /// first column) or took that mark away with its line, the ' before it stands again, unless a delete took that too.</summary>
    private void LandJump(TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (jumpLanding is not { } column)
        {
            return;
        }
        jumpLanding = null;
        int caret = selections.Primary.Caret;
        bool left = view.Mark('\'', text) is { } set && (set != caret || (column > 0 && VimMotions.LineOf(text, caret).Length == 0));
        if (!left && view.Mark(JumpBefore, text) is { } before)
        {
            SetJumpMark(before, text, view);
        }
        view.EraseMark(JumpBefore);
    }
}
