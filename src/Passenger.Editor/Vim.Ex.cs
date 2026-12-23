using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Ex commands, typed on the command line: a range of lines (%, ., $, a number, a mark, /pattern/, each with + and
/// - after it, two joined by , or ;), then :{n}, :s, :g and :v, :d, :y, :j, :&gt; and :&lt;, :normal, :noh, :set, :undo,
/// :redo, and :w (:update), :q, :wq, :x, :e, :action, :bufdo, :windo, :argdo, :cdo and :cfdo, which the host does as its
/// Save, Close Tab, open, the action named and the commands run in each file or place, each by any short name Vim's help
/// gives it; several joined by '|' the host runs in turn as one change; a command Vim mode doesn't do is said.</summary>
public sealed partial class Vim
{
    /// <summary>A command line typed: one command run, or several joined by '|' asked of the host, which runs each in turn.</summary>
    private VimResult Ex(string line, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        IReadOnlyList<string> commands = Bars(line);
        if (commands.Count > 1)
        {
            Registers.LastCommand = line;
            return Asked(VimRequestKind.Commands, line);
        }
        BeginChange(text, selections);
        return OneEx(commands.Count == 1 ? commands[0] : line, text, selections, view);
    }

    /// <summary>One ex command run; a change it makes refused where the text refuses changes.</summary>
    private VimResult OneEx(string line, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        int[]? aims = wantedFor is { } known && known.SameAs(selections) ? wanted : null;
        runAims = aims is null ? null : (selections, aims);
        (exAim, exShifted) = (null, false);
        VimResult result = ExCommand(line, text, selections, view);
        // One that changes the text or places the carets sets j and k's column afresh, but those that keep it (exAim).
        (wantedFor, wanted) = exAim is { } kept && (result.Edit?.Selections ?? result.Selections) is { } landed ? (landed, [kept])
            : (result.Edits is { Count: > 0 } || result.Selections is not null ? null : wantedFor, wanted);
        aimedByShift = exShifted ? wantedFor : null;
        return view.Refuses is { } why && result.Edits is { Count: > 0 } ? Refused(why) : result;
    }

    /// <summary>Whether the command was :&gt; or :&lt;, whose kept column (<see cref="exAim"/>) yy and Y leave the caret off.</summary>
    private bool exShifted;

    /// <summary>The carets :&gt; or :&lt; left on the first non-blank while j and k aim on at their column, from which yy and Y
    /// stay put, as Vim's do, for as long as they are <see cref="wantedFor"/>: a command that can't act or sets a mark leaves
    /// them so; null after any other ex command.</summary>
    private SelectionSet? aimedByShift;

    /// <summary>The column a line's address, :m, :t, :&gt; or :&lt; kept, which j and k go on aiming at; null for any other command.</summary>
    private int? exAim;

    private VimResult ExCommand(string line, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (line.Trim().Length > 0)
        {
            Registers.LastCommand = line;
        }
        int i = 0;
        while (i < line.Length && line[i] is ' ' or ':')
        {
            i++;
        }
        int caretLine = text.GetLineFromOffset(selections.Primary.Caret);
        if (!ReadRange(line, ref i, text, caretLine, view, out (int First, int Last)? range, out bool bothEnds, out Words? problem))
        {
            return Said(problem!);
        }
        while (i < line.Length && line[i] == ' ')
        {
            i++;
        }
        int nameStart = i;
        if (i < line.Length && line[i] is '&' or '~' or '<' or '>' or '!' or '=')
        {
            i++;
            while (i < line.Length && line[i] == line[nameStart] && line[i] is '&' or '<' or '>')
            {
                i++;
            }
        }
        else
        {
            while (i < line.Length && char.IsAsciiLetter(line[i]))
            {
                i++;
            }
        }
        string name = line[nameStart..i];
        string? whole = ExName(name);
        if (whole is null && SubstituteAgain().IsMatch(name))
        {
            // :s and one or two of its flags is :s with them (:sg is :s g).
            (i, name, whole) = (nameStart + 1, "s", "substitute");
        }
        bool bang = i < line.Length && line[i] == '!' && name is not ("" or "!");
        if (bang)
        {
            i++;
        }
        string args = line[i..];
        int last = VimMotions.LastLine(text, breakEnds);
        if (name.Length > 0 && range is { } named && Math.Max(named.First, named.Last) > last)
        {
            // A line past the last is a jump's to the last, but no command's to act on.
            return Said(VimWords.InvalidRange);
        }
        (int first, int end) = range ?? (caretLine, caretLine);
        (first, end) = (Math.Clamp(Math.Min(first, end), 0, last), Math.Clamp(Math.Max(first, end), 0, last));
        // A closed fold at either end of the lines named is taken whole.
        (first, end) = (Shown(first).First, Shown(end).Last);
        string trimmed = args.Trim();
        switch (whole ?? name)
        {
            case "":
                if (range is null)
                {
                    return VimResult.Held;
                }
                // A line's number keeps the column j and k aim at, as Neovim's 'nostartofline' keeps it.
                exAim = AimOf(text, selections.Primary.Caret, view.Indent.TabWidth);
                return Jumped(text, selections, view, KeptColumn(text, range.Value.Last < 0 ? 0 : Math.Min(range.Value.Last, last), exAim.Value, view.Indent.TabWidth));
            case "write" or "update":
                return trimmed.Length > 0 ? Said(VimWords.SavesOnlyShown(name, trimmed)) : Asked(VimRequestKind.Save);
            case "bufdo" or "windo" or "argdo" or "cdo" or "cfdo":
                VimRequestKind each = whole switch
                {
                    "bufdo" => VimRequestKind.EachFile,
                    "windo" => VimRequestKind.EachEditor,
                    "argdo" => VimRequestKind.EachTab,
                    "cdo" => VimRequestKind.EachPlace,
                    _ => VimRequestKind.EachPlaceFile,
                };
                return trimmed.Length > 0 ? Asked(each, trimmed) : Said(VimWords.ArgumentRequired);
            case "wall":
                return Asked(VimRequestKind.SaveAll);
            case "quit" or "close":
                return Asked(VimRequestKind.Close);
            case "wq" or "xit" or "exit":
                return Asked(VimRequestKind.SaveAndClose);
            case "edit":
                return trimmed.Length > 0 ? Asked(VimRequestKind.Open, trimmed) : Said(VimWords.EditNeedsName);
            case "substitute" or "&" or "&&" or "~":
                return Substitute(whole is null ? name : "s", args, first, end, range is null, text, selections, view, null);
            case "global" or "vglobal":
                return Global(whole == "vglobal" || bang, args, range is null ? (0, last) : (first, end), text, selections, view);
            case "nohlsearch":
                return new VimResult(true) { Highlight = new SearchQuery(string.Empty) };
            case "set" or "setlocal" or "setglobal":
                return Set(trimmed);
            case "delete" or "yank":
                return LinesCommand(whole == "delete" ? "d" : "y", trimmed, first, end, selections.Primary.Caret, text, view);
            case "move" or "t" or "copy":
                // The lines land keeping the column j and k aim at, as Neovim's 'nostartofline' keeps it.
                exAim = AimOf(text, selections.Primary.Caret, view.Indent.TabWidth);
                return MovedOrCopied(whole == "move", trimmed, first, end, caretLine, text, view);
            case "join":
                if (!CountAndFlags(trimmed, 0, flags: true, out int joining, out problem))
                {
                    return Said(problem!);
                }
                if (joining > 0)
                {
                    // A count joins as many lines from the range's last, two at least, as J's does.
                    ((first, end), bothEnds) = (Counted(end, Math.Max(2, joining), last), false);
                }
                // Undone to the range's first line in the caret's column.
                undoCursor ??= new UndoCursor(first, selections.Primary.Caret - text.GetLineStart(caretLine));
                // Equal ends join nothing, nor the last line: the caret goes to the range's line, in its column, j and k's kept where it stays.
                return (bothEnds && first == end ? null : Join(text, SelectionSet.Single(text.GetLineStart(first)), Math.Max(2, end - first + 1), view, spaced: !bang, Options.JoinSpaces)) is { } joined
                    ? new VimResult(true, Edits: [OnFirstNonBlank(text, joined, first)])
                    : InColumn(text, first, selections.Primary.Caret) is var stays && stays == selections.Primary.Caret
                        ? new VimResult(true) : new VimResult(true, SelectionSet.Single(stays));
            case [('>' or '<') and var shiftedBy, ..] when name.All(c => c == shiftedBy):
                if (!CountAndFlags(trimmed, 0, flags: true, out int shifting, out problem))
                {
                    return Said(problem!);
                }
                // A count shifts as many lines from the range's last.
                (first, end) = shifting > 0 ? Counted(end, shifting, last) : (first, end);
                // On the last line's first non-blank, j and k aim on at the caret's column, and undo goes to it, as Neovim's 'nostartofline' has it.
                exAim = AimOf(text, selections.Primary.Caret, view.Indent.TabWidth);
                exShifted = true;
                undoCursor ??= new UndoCursor(first, ColumnOn(text, first, exAim.Value, view.Indent.TabWidth));
                Stretch shifted = Whole(text, first, end, text.GetLineStart(first));
                VimResult moved = Shift(text, SelectionSet.Single(text.GetLineStart(first)), [shifted], shiftedBy == '>', view, name.Length, caretAtLast: true);
                TakenMarks(">", [shifted], text, moved, given: 0);
                stepTaken = true;
                if (moved.Edit is { } shift)
                {
                    return new VimResult(true, Edits: [OnFirstNonBlank(text, shift, end)]);
                }
                // Lines with nothing to shift (empty ones) take the caret to the last's first non-blank all the same, the column j and k aim at set afresh.
                wantedFor = null;
                return new VimResult(true, SelectionSet.Single(VimMotions.FirstNonBlank(text, end, breakEnds)));
            case "normal":
                // One line named is the one line run on, a closed fold's or not; two take a fold at either end whole.
                int one = range is { } alone ? Math.Clamp(alone.Last, 0, last) : caretLine;
                return Normally(range is null ? null : bothEnds ? (first, end) : (one, one), args.TrimStart(), text, selections);
            case "undo" or "redo":
                // :undo with a change's number goes through Vim's tree of undo, which Passenger's history has none of.
                return trimmed.Length > 0 ? Said(whole == "undo" ? VimWords.NotDone(line[nameStart..].Trim()) : VimWords.TrailingCharacters(trimmed))
                    : view.Refuses is { } why ? Refused(why)
                    : new VimResult(true, Action: whole == "undo" ? EditorActions.Undo : EditorActions.Redo);
            case "action":
                return trimmed.Length > 0 ? Asked(VimRequestKind.Action, trimmed) : Said(VimWords.ActionNeedsName);
        }
        return Said(VimWords.NotDone(line[nameStart..].Trim()));
    }

    /// <summary>The ex commands Vim mode does, each as Vim's help writes its name: the letters it needs, then in brackets
    /// those it may go on with (d[elete] names d, de, del, dele, delet and delete).</summary>
    private static readonly string[] ExNames =
    [
        "d[elete]", "y[ank]", "m[ove]", "t", "co[py]", "j[oin]", "norm[al]", "noh[lsearch]", "se[t]", "setl[ocal]", "setg[lobal]", "s[ubstitute]",
        "g[lobal]", "v[global]", "w[rite]", "up[date]", "wa[ll]", "q[uit]", "clo[se]", "wq", "x[it]", "exi[t]", "e[dit]", "bufd[o]", "wind[o]", "argdo",
        "cdo", "cfd[o]", "u[ndo]", "red[o]", "action",
    ];

    /// <summary>The whole name of the ex command <paramref name="written"/> names (<see cref="ExNames"/>), null for one Vim
    /// mode does not do.</summary>
    private static string? ExName(string written)
    {
        foreach (string named in ExNames)
        {
            int open = named.IndexOf('[', StringComparison.Ordinal);
            string needed = open < 0 ? named : named[..open];
            string whole = open < 0 ? named : needed + named[(open + 1)..^1];
            if (written.Length >= needed.Length && whole.StartsWith(written, StringComparison.Ordinal))
            {
                return whole;
            }
        }
        return null;
    }

    /// <summary>:s with one or two of its flags written straight after it, which Vim reads as :s with those flags, but the
    /// names Vim gives other commands (:scr, :sig, :sil, :sre).</summary>
    [GeneratedRegex("^s(?!cr$|ig$|il$|re$)[cgiIr][cegiInplr]?$", RegexOptions.CultureInvariant)]
    private static partial Regex SubstituteAgain();

    /// <summary>The lines a count after a command names: as many from the range's last line, <paramref name="end"/>, no
    /// further than the text's <paramref name="last"/>.</summary>
    private static (int First, int End) Counted(int end, int count, int last) => (end, (int)Math.Min((long)end + count - 1, last));

    /// <summary>A count and print flags (l, # and p, where <paramref name="flags"/>) after a command, from
    /// <paramref name="at"/>: the count, 0 for none; false with why where anything else follows, or the count is 0.</summary>
    private static bool CountAndFlags(string args, int at, bool flags, out int count, out Words? problem)
    {
        (count, problem) = (0, null);
        while (at < args.Length && args[at] is ' ' or '\t')
        {
            at++;
        }
        int digits = at;
        long read = 0;
        while (at < args.Length && char.IsAsciiDigit(args[at]))
        {
            read = Math.Min(read * 10 + (args[at] - '0'), int.MaxValue);
            at++;
        }
        while (at < args.Length && (args[at] is ' ' or '\t' || (flags && args[at] is 'l' or '#' or 'p')))
        {
            at++;
        }
        if (at < args.Length)
        {
            problem = VimWords.TrailingCharacters(args[at..]);
            return false;
        }
        if (at > digits && read < 1 && char.IsAsciiDigit(args[digits]))
        {
            problem = VimWords.PositiveCount;
            return false;
        }
        count = (int)read;
        return true;
    }

    private static VimResult Asked(VimRequestKind kind, string? path = null) => new(true) { Request = new VimRequest(kind, path) };

    /// <summary>One command the host runs as if typed after ':' (one of a line's parted at '|', in each file), the line
    /// typed last kept for @:.</summary>
    public VimResult RunCommand(string line, TextSnapshot text, SelectionSet selections, IVimView? view = null)
    {
        string? typed = Registers.LastCommand;
        view ??= PlainView;
        breakEnds = view.KeepsFinalLineBreak;
        folded = view.Folded(text);
        Land(text, selections, view);
        BeginChange(text, selections);
        VimResult result = OneEx(line, text, selections, view);
        Registers.LastCommand = typed;
        return Stepped(result);
    }

    /// <summary>A command line's commands, parted at each '|' after their ranges as Vim parts them: one that takes '|' as
    /// part of its own (:normal, :g, :v and the commands run in each file or place) takes the rest of the line, :s its
    /// pattern and replacement whole; elsewhere a '|' escaped (\\|) is a '|' of the command's own.</summary>
    public static IReadOnlyList<string> Bars(string line)
    {
        List<string> commands = [];
        int start = 0;
        while (start < line.Length)
        {
            int named = RangeEnd(line, start);
            int letters = named;
            while (letters < line.Length && char.IsAsciiLetter(line[letters]))
            {
                letters++;
            }
            string? name = ExName(line[named..letters]);
            bool rest = name is "normal" or "global" or "vglobal" or "bufdo" or "windo" or "argdo" or "cdo" or "cfdo";
            int end = rest ? line.Length : name is "substitute" ? PatternEnd(line, letters) : named;
            StringBuilder command = new(line[start..end]);
            while (end < line.Length && line[end] != '|')
            {
                if (line[end] == '\\' && end + 1 < line.Length && line[end + 1] == '|')
                {
                    end++;
                }
                command.Append(line[end]);
                end++;
            }
            if (command.ToString().Trim() is { Length: > 0 } one)
            {
                commands.Add(one);
            }
            start = end + 1;
        }
        return commands;
    }

    /// <summary>Where :s's pattern and replacement end, from just after its name: each taken to its delimiter not
    /// escaped, a '|' inside either its own; where no delimiter follows, the name's end.</summary>
    private static int PatternEnd(string line, int at)
    {
        while (at < line.Length && line[at] is ' ' or '\t')
        {
            at++;
        }
        if (at >= line.Length || char.IsAsciiLetterOrDigit(line[at]) || line[at] is '\\' or '"' or '|')
        {
            return at;
        }
        char delimiter = line[at];
        at++;
        while (at < line.Length && line[at] != delimiter)
        {
            at += line[at] == '\\' ? 2 : 1;
        }
        if (at >= line.Length)
        {
            return line.Length;
        }
        at++;
        while (at < line.Length && line[at] != delimiter)
        {
            at += line[at] == '\\' ? 2 : 1;
        }
        return Math.Min(at + 1, line.Length);
    }

    /// <summary>Where a command's name begins after the ':', blanks and range from <paramref name="start"/>: a pattern
    /// address taken whole, a '|' inside it its own.</summary>
    private static int RangeEnd(string line, int start)
    {
        int at = start;
        while (at < line.Length)
        {
            char c = line[at];
            if (c is '/' or '?')
            {
                at++;
                while (at < line.Length && line[at] != c)
                {
                    at += line[at] == '\\' ? 2 : 1;
                }
                at++;
            }
            else if (c == '\'')
            {
                at += 2;
            }
            else if (char.IsAsciiDigit(c) || c is '%' or '.' or '$' or ',' or ';' or '+' or '-' or ' ' or '\t' or ':')
            {
                at++;
            }
            else
            {
                break;
            }
        }
        return Math.Min(at, line.Length);
    }

    /// <summary>A plan whose caret lands on the first non-blank of a line it leaves where it was, as a line command's does.</summary>
    private EditPlan OnFirstNonBlank(TextSnapshot text, EditPlan plan, int line)
    {
        TextSnapshot after = text.Apply(plan.Edits);
        return plan with { Selections = SelectionSet.Single(VimMotions.FirstNonBlank(after, Math.Min(line, VimMotions.LastLine(after, breakEnds)), breakEnds)) };
    }

    /// <summary>The place on a line as far along it as the caret stands on its own, settled onto the line's characters.</summary>
    private int InColumn(TextSnapshot text, int line, int caret)
    {
        LineSpan to = text.GetLine(line);
        int column = caret - VimMotions.LineOf(text, caret).Start;
        return Settled(text, Math.Min(to.Start + column, to.End), breakEnds);
    }

    /// <summary>A jump to an offset: the place left kept as the mark ' and told to the host for its places.</summary>
    private VimResult Jumped(TextSnapshot text, SelectionSet selections, IVimView view, int to)
    {
        int from = selections.Primary.Caret;
        SetJumpMark(from, text, view);
        return new VimResult(true, SelectionSet.Single(Settled(text, to, breakEnds))) { JumpedFrom = from };
    }

    /// <summary>The lines a command names, from zero; none where it names none; false with why where an address fails.</summary>
    private bool ReadRange(string line, ref int i, TextSnapshot text, int caretLine, IVimView view, out (int First, int Last)? range, out bool bothEnds,
        out Words? problem)
    {
        range = null;
        bothEnds = false;
        problem = null;
        if (i < line.Length && line[i] == '%')
        {
            i++;
            range = (0, VimMotions.LastLine(text, breakEnds));
            bothEnds = true;
            return true;
        }
        int current = caretLine;
        if (!Address(line, ref i, text, current, view, out int? first, out problem))
        {
            return false;
        }
        if (i < line.Length && line[i] is ',' or ';')
        {
            if (line[i] == ';' && first is { } here)
            {
                current = here;
            }
            i++;
            if (!Address(line, ref i, text, current, view, out int? second, out problem, afterComma: true))
            {
                return false;
            }
            range = (first ?? caretLine, second ?? current);
            bothEnds = true;
            return true;
        }
        range = first is { } only ? (only, only) : null;
        return true;
    }

    /// <summary>One address, with its + and - after it: . $ a number, a mark ('x) or a pattern's next (/x/) or last
    /// (?x?) line; null where none stands. After a range's comma, the + and - count from the last line of a closed fold
    /// the line before them stands in.</summary>
    private bool Address(string line, ref int i, TextSnapshot text, int current, IVimView view, out int? address, out Words? problem, bool afterComma = false)
    {
        address = null;
        problem = null;
        if (i >= line.Length)
        {
            return true;
        }
        char c = line[i];
        if (c == '.')
        {
            address = current;
            i++;
        }
        else if (c == '$')
        {
            address = VimMotions.LastLine(text, breakEnds);
            i++;
        }
        else if (char.IsAsciiDigit(c))
        {
            int start = i;
            while (i < line.Length && char.IsAsciiDigit(line[i]))
            {
                i++;
            }
            address = (int)Math.Min(long.Parse(line[start..i], CultureInfo.InvariantCulture), int.MaxValue) - 1;
        }
        else if (c == '\'' && i + 1 < line.Length)
        {
            char mark = line[i + 1];
            i += 2;
            if (view.Mark(mark == '`' ? '\'' : mark, text) is not { } at)
            {
                problem = view.MarkPastEnd(mark) ? VimWords.MarkInvalidLine : VimWords.MarkNotSet;
                return false;
            }
            address = text.GetLineFromOffset(at);
        }
        else if (c is '/' or '?')
        {
            int end = Delimiter(line, i + 1, c);
            string pattern = end < 0 ? line[(i + 1)..] : line[(i + 1)..end];
            i = end < 0 ? line.Length : end + 1;
            if (pattern.Length == 0 && Registers.LastSearch is { } last)
            {
                pattern = last.Pattern;
            }
            if (QueryOf(pattern, out problem) is not { } query || Matches(text, query, out problem) is not { } matches)
            {
                return false;
            }
            int from = c == '/' ? text.GetLine(current).EndIncludingBreak : text.GetLineStart(current);
            int index = c == '/' ? FirstAfter(matches, from - 1, false) : LastBefore(matches, from, false);
            if (index < 0 && matches.Count > 0 && Options.WrapScan)
            {
                index = c == '/' ? 0 : matches.Count - 1;
            }
            if (index < 0)
            {
                problem = VimWords.PatternNotFound(pattern);
                return false;
            }
            address = text.GetLineFromOffset(matches[index].Start);
        }
        if (afterComma && i < line.Length && line[i] is '+' or '-')
        {
            address = Shown(address ?? current).Last;
        }
        while (i < line.Length && line[i] is '+' or '-')
        {
            int sign = line[i] == '+' ? 1 : -1;
            i++;
            int start = i;
            while (i < line.Length && char.IsAsciiDigit(line[i]))
            {
                i++;
            }
            int by = i > start ? int.Parse(line[start..i], CultureInfo.InvariantCulture) : 1;
            address = (address ?? current) + (sign * by);
        }
        // Line 0 stands for the first, as Vim takes it; one before it is no line.
        if (address is < -1)
        {
            problem = VimWords.InvalidRange;
            return false;
        }
        return true;
    }

    /// <summary>:s: each match of the pattern (the last search's where none is given) on the lines named replaced, one
    /// step of undo, flags g (every match; gdefault turns it round), i and I (case), n (count only), e (no error) and &amp;
    /// (the last flags); :&amp;, :&amp;&amp; and :~ do the last again. Only <paramref name="only"/>'s lines where given (:g).</summary>
    private VimResult Substitute(string name, string args, int first, int end, bool noRange, TextSnapshot text, SelectionSet selections, IVimView view, HashSet<int>? only)
    {
        string pattern;
        string replacement;
        string flags;
        string rest;
        bool again = name is "&" or "&&" or "~" || args.Length == 0 || char.IsAsciiLetterOrDigit(args[0]) || args[0] is ' ' or '&' or '"' or '|';
        if (again)
        {
            if (Registers.LastSubstitute is not { } last)
            {
                return Said(VimWords.NoPreviousPattern);
            }
            pattern = name == "~" && Registers.LastSearch is { } search ? search.Pattern : last.Pattern;
            replacement = last.Replacement;
            flags = name == "&&" ? last.Flags : string.Empty;
            rest = args.TrimStart();
            if (rest.StartsWith('&'))
            {
                flags = last.Flags;
                rest = rest[1..];
            }
        }
        else
        {
            char delimiter = args[0];
            int split = Delimiter(args, 1, delimiter);
            pattern = split < 0 ? args[1..] : args[1..split];
            int closing = split < 0 ? -1 : Delimiter(args, split + 1, delimiter);
            replacement = split < 0 ? string.Empty : closing < 0 ? args[(split + 1)..] : args[(split + 1)..closing];
            rest = closing < 0 ? string.Empty : args[(closing + 1)..];
            flags = string.Empty;
            if (rest.StartsWith('&'))
            {
                flags = Registers.LastSubstitute?.Flags ?? string.Empty;
                rest = rest[1..];
            }
            if (pattern.Length == 0)
            {
                if (Registers.LastSearch is not { } search)
                {
                    return Said(VimWords.NoPreviousPattern);
                }
                pattern = search.Pattern;
            }
            if (replacement == "~")
            {
                replacement = Registers.LastSubstitute?.Replacement ?? string.Empty;
            }
        }
        int read = 0;
        while (read < rest.Length && rest[read] is 'g' or 'c' or 'e' or 'i' or 'I' or 'n' or 'p' or '#' or 'l' or 'r')
        {
            read++;
        }
        flags += rest[..read];
        string countText = rest[read..].Trim();
        if (countText.Length > 0)
        {
            if (!int.TryParse(countText, NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1)
            {
                return Said(VimWords.TrailingCharacters(countText));
            }
            // A count goes on from the range's last line, a closed fold's last for one it ends in.
            first = end;
            end = Math.Min(first + count - 1, VimMotions.LastLine(text, breakEnds));
        }
        if (flags.Contains('c', StringComparison.Ordinal))
        {
            return Said(VimWords.NoConfirmFlag);
        }
        if (replacement.StartsWith("\\=", StringComparison.Ordinal))
        {
            return Said(VimWords.NoReplacementExpression);
        }
        string? previous = Registers.LastSubstitute?.Replacement;
        Registers.LastSubstitute = (pattern, replacement, flags.Replace("n", string.Empty, StringComparison.Ordinal));
        Registers.LastSearch = new VimSearch(pattern, false);
        bool every = flags.Count(f => f == 'g') % 2 == 1 != Options.GlobalDefault;
        bool ignore = flags.LastIndexOfAny(['i', 'I']) is var at and >= 0 ? flags[at] == 'i' : Options.IgnoreCase;
        VimPattern translated = VimPatterns.Translate(pattern, ignore, flags.Contains('I', StringComparison.Ordinal) ? false : Options.SmartCase && !flags.Contains('i', StringComparison.Ordinal));
        if (translated.Problem is { } problem)
        {
            return Said(problem);
        }
        Regex regex = new(translated.Regex, RegexOptions.CultureInvariant | RegexOptions.Multiline | (translated.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase), TextSearch.AtOnce);
        (string lines, int[] starts) = LinesFrom(text, first);
        List<TextEdit> edits = [];
        int matched = 0;
        HashSet<int> changedLines = [];
        int lastLine = -1;
        int reached = 0;
        try
        {
            for (int line = first; line <= end; line++)
            {
                if (only is not null && !only.Contains(line))
                {
                    continue;
                }
                int lineStart = starts[line - first];
                int lineEnd = line - first + 1 < starts.Length ? starts[line - first + 1] - 1 : lines.Length;
                int from = Math.Max(lineStart, reached);
                while (from <= lineEnd)
                {
                    Match match = regex.Match(lines, from);
                    if (!match.Success || match.Index > lineEnd)
                    {
                        break;
                    }
                    matched++;
                    changedLines.Add(line);
                    lastLine = line;
                    int start = OffsetIn(text, first, starts, match.Index);
                    int stop = OffsetIn(text, first, starts, match.Index + match.Length);
                    edits.Add(new TextEdit(start, stop - start, VimPatterns.Replace(replacement, match, previous, view.LineEnding)));
                    reached = match.Index + match.Length;
                    from = match.Length == 0 ? reached + 1 : reached;
                    if (!every)
                    {
                        break;
                    }
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return Said(TextSearch.RegexStopped);
        }
        int caretLine = text.GetLineFromOffset(selections.Primary.Caret);
        if (matched == 0)
        {
            return flags.Contains('e', StringComparison.Ordinal) || only is not null ? new VimResult(true) : Said(VimWords.PatternNotFound(pattern));
        }
        if (flags.Contains('n', StringComparison.Ordinal))
        {
            return new VimResult(true, SelectionSet.Single(VimMotions.FirstNonBlank(text, caretLine, breakEnds))) { Message = VimWords.MatchesOnLines(matched, changedLines.Count), Highlight = SearchShown() };
        }
        TextSnapshot after = text.Apply(edits);
        int landing = TextEditing.MapOffset(text.GetLineStart(lastLine), edits, false);
        int landedLine = after.GetLineFromOffset(Math.Min(landing, after.Length));
        // Lines a replacement split put the caret on the last of them, as Vim's does.
        landedLine = Math.Min(landedLine + edits.Where(e => text.GetLineFromOffset(e.Start) == lastLine).Sum(e => e.Text.Count(c => c == '\n')), VimMotions.LastLine(after, breakEnds));
        EditPlan plan = new(edits, SelectionSet.Single(VimMotions.FirstNonBlank(after, landedLine, breakEnds)), EditKind.Other);
        // [ and ] at the range's ends, . at the first line changed; under :g each at the last line changed, as its last :s.
        int firstChanged = after.GetLineFromOffset(Math.Min(TextEditing.MapOffset(text.GetLineStart(changedLines.Min()), edits, false), after.Length));
        int rangeEnd = after.GetLineFromOffset(Math.Min(TextEditing.MapOffset(text.GetLine(end).End, edits, true), after.Length));
        int lastChanged = after.GetLineFromOffset(Math.Min(TextEditing.MapOffset(text.GetLineStart(lastLine), edits, false), after.Length));
        LandAt('[', only is null ? first : lastChanged, 0);
        LandAt(']', only is null ? rangeEnd : lastChanged, 0);
        LandAt('.', only is null ? firstChanged : lastChanged, 0);
        // Vim keeps each line's substitute apart: its redo leaves . on the last line it makes again, its undo the cursor at the first line's start.
        undoLines = new UndoLines(changedLines.Min(), lastLine) { RedoDot = UndoDot.Last };
        undoCursor ??= new UndoCursor(changedLines.Min(), 0);
        Words? said = changedLines.Count > 2 ? VimWords.SubstitutionsOnLines(matched, changedLines.Count) : null;
        return new VimResult(true, Edits: [plan]) { Message = said, Highlight = SearchShown() };
    }

    /// <summary>The text from a line to the end with every break "\n", and where each line starts in it.</summary>
    private static (string Text, int[] Starts) LinesFrom(TextSnapshot text, int first)
    {
        int last = text.LineCount - 1;
        StringBuilder made = new();
        int[] starts = new int[last - first + 1];
        for (int line = first; line <= last; line++)
        {
            starts[line - first] = made.Length;
            LineSpan span = text.GetLine(line);
            made.Append(text.GetText(span.Start, span.Length));
            if (span.BreakLength > 0)
            {
                made.Append('\n');
            }
        }
        return (made.ToString(), starts);
    }

    /// <summary>An offset of <see cref="LinesFrom"/>'s text as one of the text's own.</summary>
    private static int OffsetIn(TextSnapshot text, int first, int[] starts, int offset)
    {
        int index = Math.Max(0, Passenger.Core.Sorted.FirstAfter(starts.AsSpan(), offset) - 1);
        LineSpan line = text.GetLine(first + index);
        int column = offset - starts[index];
        return column <= line.Length ? line.Start + column : line.EndIncludingBreak;
    }

    /// <summary>:g and :v: the command after the pattern (d, s, normal, or p by default) on each line that matches (or
    /// doesn't), as one step of undo.</summary>
    private VimResult Global(bool not, string args, (int First, int Last) range, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (args.Length == 0)
        {
            return Said(VimWords.NoPreviousPattern);
        }
        char delimiter = args[0];
        int split = Delimiter(args, 1, delimiter);
        string pattern = split < 0 ? args[1..] : args[1..split];
        string command = split < 0 ? string.Empty : args[(split + 1)..].Trim();
        if (pattern.Length == 0 && Registers.LastSearch is { } search)
        {
            pattern = search.Pattern;
        }
        Registers.LastSearch = new VimSearch(pattern, false);
        if (QueryOf(pattern, out Words? problem) is not { } query || Matches(text, query, out problem) is not { } matches)
        {
            return Said(problem ?? VimWords.PatternUnread);
        }
        HashSet<int> hit = [.. matches.Select(m => text.GetLineFromOffset(m.Start))];
        List<int> lines = [.. Enumerable.Range(range.First, range.Last - range.First + 1).Where(l => hit.Contains(l) != not)];
        if (lines.Count == 0)
        {
            return Said(not ? VimWords.PatternInEveryLine : VimWords.PatternNotFound(pattern));
        }
        int nameEnd = 0;
        while (nameEnd < command.Length && char.IsAsciiLetter(command[nameEnd]))
        {
            nameEnd++;
        }
        string name = command[..nameEnd];
        switch (name)
        {
            case "" or "p" or "print":
                return new VimResult(true) { Highlight = SearchShown() };
            case "d" or "de" or "del" or "delete" when view.Refuses is { } why:
                // Each line's :d refused in turn, the caret ends on the last, as Vim's does.
                return Refused(why, SelectionSet.Single(text.GetLineStart(lines[^1])));
            case "d" or "de" or "del" or "delete":
                // Lines next to each other go as one, so the last line's going takes the break before it.
                List<Stretch> taken = [];
                for (int at = 0; at < lines.Count;)
                {
                    int run = at;
                    while (run + 1 < lines.Count && lines[run + 1] == lines[run] + 1)
                    {
                        run++;
                    }
                    taken.Add(Whole(text, lines[at], lines[run], text.GetLineStart(lines[at])));
                    at = run + 1;
                }
                ChangeMade? keep = lastChange;
                VimResult deleted = Act(new Command([], 0, '_', "d", "line", null), "d", taken, text, SelectionSet.Single(text.GetLineStart(lines[^1])), view);
                lastChange = keep;
                foreach (int line in lines)
                {
                    // Each line is deleted in turn, so register 1 holds the last and those before shift down.
                    Registers.Delete(null, new VimRegister([Taken(text, Whole(text, line, line, 0))], true), false);
                }
                // [ ] and . where the last line went, as the last of the deletes one by one leaves them.
                LandAt('[', lines[^1] - (lines.Count - 1), 0);
                LandAt(']', lines[^1] - (lines.Count - 1), 0);
                LandAt('.', lines[^1] - (lines.Count - 1), 0);
                // The caret goes to the line after the last one deleted, as Vim's does.
                return deleted.Edit is { } plan
                    ? new VimResult(true, Edits: [OnFirstNonBlank(text, plan, lines[^1] - (lines.Count - 1))]) { Highlight = SearchShown() }
                    : deleted;
            case "s" or "substitute":
                return Substitute("s", command[nameEnd..], range.First, range.Last, false, text, selections, view, [.. lines]);
            case "norm" or "norma" or "normal":
                return Normally(null, command[nameEnd..].TrimStart(), text, selections, lines);
        }
        return Said(VimWords.GlobalTakes(command));
    }

    /// <summary>:d and :y over lines, into the register named after them, a count after that taking as many lines from
    /// the range's last (a closed fold's last for one it ends in) and :d's print flags (l, # and p) passed over; :y leaves
    /// the caret where it stands.</summary>
    private VimResult LinesCommand(string op, string args, int first, int end, int caret, TextSnapshot text, IVimView view)
    {
        // :d's # flag may come straight after its name, before the register.
        int read = 0;
        while (op == "d" && read < args.Length && args[read] is '#' or ' ' or '\t')
        {
            read++;
        }
        char? register = read < args.Length && VimRegisters.Names(args[read]) && !char.IsAsciiDigit(args[read]) ? args[read] : null;
        read += register is null ? 0 : 1;
        if (!CountAndFlags(args, read, flags: op == "d", out int count, out Words? problem))
        {
            return Said(problem!);
        }
        if (count > 0)
        {
            (first, end) = Counted(end, count, VimMotions.LastLine(text, breakEnds));
        }
        ChangeMade? keep = lastChange;
        int at = op == "y" ? caret : text.GetLineStart(first);
        // :d is undone to its first line in the column the caret aims at, as Neovim's 'nostartofline' has it.
        undoCursor ??= op == "d" ? new UndoCursor(first, ColumnOn(text, first, AimOf(text, caret, view.Indent.TabWidth), view.Indent.TabWidth)) : null;
        List<Stretch> taken = [Whole(text, first, end, text.GetLineStart(first))];
        VimResult result = Act(new Command([], 0, register, op, "line", null), op, [taken[0] with { Caret = at, Landing = at, Aim = FirstNonBlankAim }], text, SelectionSet.Single(at), view);
        lastChange = keep;
        if (!result.MessageIsError)
        {
            // [ and ] about the lines, from their first line's start, as d and y over lines set them.
            TakenMarks(op, taken, text, result, given: 0);
        }
        // :y places no caret, so the column j and k aim for is kept.
        return op == "y" ? result with { Selections = null } : result;
    }

    /// <summary>:m and :t: the lines named moved, or copied, below the line the address after them names (0 for above the
    /// first, its + and - counted from the caret's line), the caret on the first non-blank of the last line put; a move
    /// into its own lines refused. A move takes the lines between round the lines named, so what is in them (a mark, a
    /// fold) goes with them.</summary>
    private VimResult MovedOrCopied(bool move, string args, int first, int end, int caretLine, TextSnapshot text, IVimView view)
    {
        int at = 0;
        if (!Address(args, ref at, text, caretLine, view, out int? named, out Words? problem))
        {
            return Said(problem!);
        }
        if (named is not { } below || args[at..].Trim().Length > 0)
        {
            return Said(VimWords.InvalidAddress);
        }
        if (below > VimMotions.LastLine(text, breakEnds))
        {
            return Said(VimWords.InvalidRange);
        }
        if (move && below >= first && below < end)
        {
            return Said(VimWords.MoveIntoItself);
        }
        int count = end - first + 1;
        int landed = move && below >= end ? below : below + count;
        int tab = view.Indent.TabWidth;
        int aim = exAim ?? 0;
        if (move && (below == end || below == first - 1))
        {
            return new VimResult(true, SelectionSet.Single(AtColumn(text, end, aim, tab, breakEnds)));
        }
        // A copy is undone where the caret stood, as a put; a move as Vim's two entries of it, the lines put and those taken.
        undoCursor ??= move && commandCaret is { } caret ? MoveEntries(caret, first, end, below, text) : commandCaret;
        string eol = view.LineEnding;
        // A copy puts the lines named below the line named; a move puts the lines between on the other side of them.
        (int From, int To, int Below) put = !move ? (first, end, below) : below < first ? (below + 1, first - 1, end) : (end + 1, below, first - 1);
        LineSpan top = text.GetLine(put.From);
        LineSpan bottom = text.GetLine(put.To);
        string lines = text.GetText(top.Start, bottom.End - top.Start);
        LineSpan under = put.Below >= 0 ? text.GetLine(put.Below) : default;
        // An emptied text is the one empty line its final line break ends.
        TextEdit added = text.Length == 0 && breakEnds ? new TextEdit(0, 0, eol + eol)
            : put.Below < 0 ? new TextEdit(0, 0, lines + eol)
            : move ? new TextEdit(under.End, 0, eol + lines) : BelowEmptyLine(text, new TextEdit(under.End, 0, eol + lines), eol);
        List<TextEdit> edits = [added];
        if (move)
        {
            Stretch taken = Whole(text, put.From, put.To, top.Start);
            edits.Add(new TextEdit(taken.Start, taken.End - taken.Start, string.Empty));
            edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        }
        TextSnapshot after = text.Apply(edits);
        LineSpan moving = text.GetLine(first);
        // Vim's undo keeps none of the lines about a copy's; a move's as a put of the lines and a delete, its marks by the entry it took last.
        int left = below < first ? first + count : first;
        (int, int, int, int)[] entries = [(below + 1, below + count, below + 1, below), (left, left - 1, left, left + count - 1)];
        undoLines = !move ? new UndoLines(put.Below + 1, put.Below)
            : below >= end ? new UndoLines(first, below) { UndoPast = 1, UndoDot = UndoDot.Last, Entries = entries }
            : new UndoLines(below + 1, end) { RedoPast = 1, RedoDot = UndoDot.Last, Entries = entries };
        // [ and ] at the lines put, . there too for a copy, for a move where the lines went from where that is above.
        LandAt('[', landed - count + 1, 0);
        LandAt(']', landed, 0);
        LandAt('.', move && below >= first ? first : landed - count + 1, 0);
        EditPlan plan = new(edits, SelectionSet.Single(AtColumn(after, landed, aim, tab, breakEnds)), EditKind.Other)
        {
            // The lines named go where they land as much as the lines between go past them.
            Moved = move ? [new TextMove(top.Start, lines.Length, after.GetLineStart(below < first ? landed + 1 : first)),
                new TextMove(moving.Start, text.GetLine(end).End - moving.Start, after.GetLineStart(landed - count + 1))] : [],
        };
        return new VimResult(true, Edits: [plan]);
    }

    /// <summary>Where Vim's undo and redo of :m's move of the lines <paramref name="first"/> to <paramref name="end"/> below
    /// <paramref name="below"/> leave the cursor, Vim keeping the move as two entries, the lines put below there and then
    /// those taken from their place, each by its lines' numbers as the text stood when it was made; an entry ending the text
    /// reaching a line higher where its undo or redo puts lines back.</summary>
    private UndoCursor MoveEntries(UndoCursor caret, int first, int end, int below, TextSnapshot text)
    {
        int count = end - first + 1;
        int last = VimMotions.LastLine(text, breakEnds);
        (int, int) put = (below, below + 1);
        (int, int) madeAgain = (below == last ? below - 1 : below, below + count + 1);
        return below > end
            ? caret with { Undone = new EntriesCursor(first, put, (first - 1, end + 1)), Redone = new EntriesCursor(below + 1, madeAgain, (first - 1, first)) }
            : caret with { Undone = new EntriesCursor(end + 1, put, (end == last ? end - 1 : end, end + count + 1)), Redone = new EntriesCursor(below + 1, madeAgain, (end, end + 1)) };
    }

    /// <summary>:normal: its keys pressed on the caret's line, or at the start of each line named, each line found by
    /// its count from the text's end (which the runs above it leave as it was), each run ended as Escape ends it.</summary>
    private VimResult Normally((int First, int Last)? range, string keys, TextSnapshot text, SelectionSet selections, IReadOnlyList<int>? lines = null)
    {
        if (keys.Length == 0)
        {
            return VimResult.Held;
        }
        List<string> pressed = VimKeys.Pressed(keys);
        IReadOnlyList<int> each = lines ?? (range is { } r ? [.. Enumerable.Range(r.First, r.Last - r.First + 1)] : []);
        if (each.Count == 0)
        {
            return new VimResult(true) { Replay = [.. pressed, VimKeys.Escape], Played = pressed.Count + 1 };
        }
        List<string> replay = [];
        int last = VimMotions.LastLine(text, breakEnds);
        foreach (int line in each)
        {
            replay.Add(VimKeys.Go + (last - line).ToString(CultureInfo.InvariantCulture));
            replay.AddRange(pressed);
            replay.Add(VimKeys.Escape);
        }
        return new VimResult(true, selections) { Replay = replay, Played = replay.Count };
    }

    /// <summary>:set: each option named turned on (name), off (noname), round (invname, name!) or said (name?); with none,
    /// those that differ from their defaults said. A change of the line numbers, those it made before an option it refused
    /// too, is asked of the host.</summary>
    private VimResult Set(string args)
    {
        LineNumbering numbers = Options.Numbers;
        VimResult result = SetEach(args);
        return Options.Numbers == numbers ? result : result with { Request = new VimRequest(VimRequestKind.LineNumbers) };
    }

    private VimResult SetEach(string args)
    {
        if (args.Length == 0 || args == "all")
        {
            List<string> differ = [];
            VimOptions defaults = new();
            foreach ((string name, Func<VimOptions, bool> get, Action<VimOptions, bool> _) in OptionTable)
            {
                if (get(Options) != get(defaults))
                {
                    differ.Add(get(Options) ? name : "no" + name);
                }
            }
            foreach ((string name, string _, int _, Func<VimOptions, int> get, Action<VimOptions, int> _) in NumberTable)
            {
                if (get(Options) != get(defaults))
                {
                    differ.Add(string.Create(CultureInfo.InvariantCulture, $"{name}={get(Options)}"));
                }
            }
            return Said(differ.Count == 0 ? VimWords.OptionsAsBegun : Words.Verbatim(string.Join("  ", differ)), error: false);
        }
        List<string> answers = [];
        SearchQuery? highlight = null;
        foreach (string item in args.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string word = item.TrimEnd('?', '!');
            bool ask = item.EndsWith('?');
            bool flip = item.EndsWith('!') || word.StartsWith("inv", StringComparison.Ordinal);
            bool off = !flip && word.StartsWith("no", StringComparison.Ordinal) && Option(word[2..]) is not null;
            string name = off ? word[2..] : word.StartsWith("inv", StringComparison.Ordinal) ? word[3..] : word;
            if (name.Contains('=', StringComparison.Ordinal) || name.Contains(':', StringComparison.Ordinal))
            {
                name = name[..name.IndexOfAny(['=', ':'])];
            }
            if (word is "nocompatible" or "nocp" || (ask && word is "compatible" or "cp"))
            {
                // Vim mode is never Vi's compatible one, which a vimrc's set nocompatible asks for.
                if (ask)
                {
                    answers.Add("nocompatible");
                }
                continue;
            }
            if (Array.Find(NumberTable, o => o.Name == name || o.Short == name) is { Name: not null } number)
            {
                int equals = item.IndexOfAny(['=', ':']);
                if (equals < 0 || ask)
                {
                    answers.Add(string.Create(CultureInfo.InvariantCulture, $"{number.Name}={number.Get(Options)}"));
                    continue;
                }
                if (!int.TryParse(item.AsSpan(equals + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int given))
                {
                    return Said(VimWords.NumberRequired(item));
                }
                if (given < number.Least)
                {
                    return Said(VimWords.ArgumentPositive(item));
                }
                number.Set(Options, given);
                continue;
            }
            if (Option(name) is not { } option)
            {
                return Said(name is "sw" or "shiftwidth" or "ts" or "tabstop" or "et" or "expandtab" or "sts" or "softtabstop" or "ai" or "autoindent"
                    ? VimWords.OptionIsIndent(name)
                    : SettingOf(name) is { } setting
                        ? VimWords.OptionIsSetting(name, setting, PlacePath.Of(VimWords.SettingsWindow, VimWords.EditorPage))
                        : VimWords.UnknownOption(name));
            }
            bool now = option.Get(Options);
            if (ask)
            {
                answers.Add(now ? option.Name : "no" + option.Name);
                continue;
            }
            bool value = flip ? !now : !off;
            option.Set(Options, value);
            if (option.Name == "hlsearch")
            {
                highlight = value ? SearchShown() ?? new SearchQuery(string.Empty) : new SearchQuery(string.Empty);
            }
        }
        return new VimResult(true) { Message = answers.Count > 0 ? Words.Verbatim(string.Join("  ", answers)) : null, Highlight = highlight };
    }

    /// <summary>The row of Settings' Editor page a Vim option is in Passenger, by the option's name or short name; null for
    /// one Passenger has no row for.</summary>
    private static Words? SettingOf(string name) => name switch
    {
        "wrap" => VimWords.RowSoftWrap,
        "list" => VimWords.RowWhitespaces,
        _ => null,
    };

    private static readonly (string Name, Func<VimOptions, bool> Get, Action<VimOptions, bool> Set)[] OptionTable =
    [
        ("ignorecase", o => o.IgnoreCase, (o, v) => o.IgnoreCase = v),
        ("smartcase", o => o.SmartCase, (o, v) => o.SmartCase = v),
        ("hlsearch", o => o.HighlightSearch, (o, v) => o.HighlightSearch = v),
        ("wrapscan", o => o.WrapScan, (o, v) => o.WrapScan = v),
        ("joinspaces", o => o.JoinSpaces, (o, v) => o.JoinSpaces = v),
        ("gdefault", o => o.GlobalDefault, (o, v) => o.GlobalDefault = v),
        ("timeout", o => o.Timeout, (o, v) => o.Timeout = v),
        ("ttimeout", o => o.KeyCodeTimeout, (o, v) => o.KeyCodeTimeout = v),
        // The two are one setting of three: number off takes relative numbering with it, relativenumber on brings numbers.
        ("number", o => o.Numbers != LineNumbering.Off, (o, v) => o.Numbers = !v ? LineNumbering.Off : o.Numbers == LineNumbering.Off ? LineNumbering.On : o.Numbers),
        ("relativenumber", o => o.Numbers == LineNumbering.Relative,
            (o, v) => o.Numbers = v ? LineNumbering.Relative : o.Numbers == LineNumbering.Relative ? LineNumbering.On : o.Numbers),
    ];

    /// <summary>The options of a number, by name and short name, with the least each takes.</summary>
    private static readonly (string Name, string Short, int Least, Func<VimOptions, int> Get, Action<VimOptions, int> Set)[] NumberTable =
    [
        ("textwidth", "tw", 0, o => o.TextWidth, (o, v) => o.TextWidth = v),
        ("timeoutlen", "tm", 0, o => o.TimeoutLength, (o, v) => o.TimeoutLength = v),
        ("ttimeoutlen", "ttm", -1, o => o.KeyCodeTimeoutLength, (o, v) => o.KeyCodeTimeoutLength = v),
    ];

    private static (string Name, Func<VimOptions, bool> Get, Action<VimOptions, bool> Set)? Option(string name)
    {
        string full = name switch
        {
            "ic" => "ignorecase", "scs" => "smartcase", "hls" => "hlsearch", "ws" => "wrapscan", "js" => "joinspaces", "gd" => "gdefault", "to" => "timeout",
            "nu" => "number", "rnu" => "relativenumber", _ => name,
        };
        foreach ((string Name, Func<VimOptions, bool> Get, Action<VimOptions, bool> Set) option in OptionTable)
        {
            if (option.Name == full)
            {
                return option;
            }
        }
        return null;
    }
}
