using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Normal mode's commands: a count and a register, then a motion, an operator with its own count and a motion,
/// a text object or itself doubled, or one of the commands that edit alone.</summary>
public sealed partial class Vim
{
    /// <summary>A command read whole: its keys after the count (for . to make again), the counts multiplied (0 for none
    /// typed), the register named, the operator if any, and the motion, object or command with the key it takes.</summary>
    private sealed record Command(IReadOnlyList<string> Keys, int Count, char? Register, string? Operator, [property: IdentifierOf(typeof(VimKeys))] string Name, string? Argument)
    {
        /// <summary>The v, V or CTRL-V typed after the operator, which forces its motion or object characterwise, linewise
        /// or blockwise; null where none was.</summary>
        [IdentifierOf(typeof(VimKeys))]
        public string? Forced { get; init; }
    }

    /// <summary>The column an operator's j or k aims at, set while the operator runs from a caret whose own j and k aim at it.</summary>
    private int? operatorAim;

    /// <summary>Set for a . pressed where j and k aim at the line's end, which takes a block made again to each line's end.</summary>
    private bool againToEnd;

    /// <summary>Whether the visual change . makes again took its stretch to its line's end by $, as Ctrl-A and Ctrl-X take it.</summary>
    private bool againAtEnd;

    /// <summary>The column the caret's j and k aimed at as . was pressed, which the change it makes again aims its j or k at.</summary>
    private int? againAim;

    /// <summary>The column j and k aim at from each caret . takes a visual stretch again from, while it does; else empty.</summary>
    private int[] againAims = [];

    /// <summary>The carets a command began at and the columns their j and k aimed at then, where they aimed any.</summary>
    private (SelectionSet Carets, int[] Columns)? runAims;

    private static readonly HashSet<string> SingleMotions =
        ["h", "l", "j", "k", "0", "^", "$", "|", "w", "W", "b", "B", "e", "E", "G", ";", ",", "%", "{", "}", "(", ")", "H", "M", "L", VimKeys.Backspace, VimKeys.Enter, " ", "+", "-", "_", "n", "N", "*", "#"];

    private static readonly HashSet<string> GMotions = ["g", "e", "E", "j", "k", "_", "*", "#"];

    /// <summary>The motions [ and ] begin: by sections ([[ ]] [] ][) and to an unmatched brace or parenthesis ([{ ]} [( ]).</summary>
    private static readonly HashSet<string> BracketMotions = ["[[", "]]", "[]", "][", "[{", "]}", "[(", "])", "[z", "]z"];

    private static readonly HashSet<string> Simple = ["x", "X", "s", "S", "C", "D", "Y", "J", "~", "i", "a", "I", "A", "o", "O", "u", "p", "P", ".", "v", "V", VimKeys.CtrlV, "R", VimKeys.CtrlO, VimKeys.CtrlI, VimKeys.Tab, VimKeys.CtrlD, VimKeys.CtrlU,
        VimKeys.CtrlA, VimKeys.CtrlX, VimKeys.CtrlE, VimKeys.CtrlY, VimKeys.CtrlF, VimKeys.CtrlB, VimKeys.CtrlL];

    /// <summary>The commands that change the text, or begin insert or replace mode, without an operator: refused alone where the
    /// text refuses changes (x and its kind are operators' and refused by the operator).</summary>
    private static readonly HashSet<string> Changing = ["i", "a", "I", "gI", "gi", "A", "o", "O", "R", "u", "p", "P", "gp", "gP", "r", "J", "gJ", "~", VimKeys.CtrlA, VimKeys.CtrlX];

    /// <summary>The commands g begins that are neither motions nor operators.</summary>
    private static readonly HashSet<string> GCommands = ["v", "J", "p", "P", "I", "i"];

    /// <summary>The command the keys make, null where they make none; <paramref name="incomplete"/> while more keys may
    /// still make one.</summary>
    private static Command? Parse(List<string> keys, out bool incomplete)
    {
        incomplete = false;
        int i = 0;
        long count = 0;
        long current = 0;
        char? register = null;
        while (i < keys.Count)
        {
            string key = keys[i];
            if (key.Length == 1 && char.IsAsciiDigit(key[0]) && (key[0] != '0' || current > 0))
            {
                current = Math.Min(current * 10 + (key[0] - '0'), int.MaxValue);
                i++;
            }
            else if (key == "\"")
            {
                if (i + 1 >= keys.Count)
                {
                    incomplete = true;
                    return null;
                }
                if (keys[i + 1].Length != 1 || !VimRegisters.Names(keys[i + 1][0]))
                {
                    return null;
                }
                register = keys[i + 1][0];
                count = Multiply(count, current);
                current = 0;
                i += 2;
            }
            else
            {
                break;
            }
        }
        count = Multiply(count, current);
        if (i >= keys.Count)
        {
            incomplete = true;
            return null;
        }
        // What . presses again: the register and the command, never a count, which it may replace.
        List<string> body = register is { } named ? ["\"", named.ToString()] : [];
        string first = keys[i];
        string? op = first is "d" or "c" or "y" or ">" or "<" or "=" ? first : null;
        if (op is null && first == "g")
        {
            if (i + 1 >= keys.Count)
            {
                incomplete = true;
                return null;
            }
            op = keys[i + 1] is "~" or "u" or "U" or "q" or "w" ? "g" + keys[i + 1] : null;
        }
        if (op is null)
        {
            (string? name, string? argument, int used) = Motion(keys, i, out incomplete);
            if (name is null && !incomplete && Simple.Contains(first))
            {
                (name, used) = (first, 1);
            }
            if (name is null && !incomplete && first == "m")
            {
                if (i + 1 >= keys.Count)
                {
                    incomplete = true;
                    return null;
                }
                (name, argument, used) = keys[i + 1].Length == 1 ? (first, keys[i + 1], 2) : (null, null, 0);
            }
            if (name is null && !incomplete && first is "q" or "@")
            {
                if (i + 1 >= keys.Count)
                {
                    incomplete = true;
                    return null;
                }
                string which = keys[i + 1];
                bool fits = which.Length == 1 && (char.IsAsciiLetterOrDigit(which[0]) || which[0] == '"' || (first == "@" && which[0] is '@' or ':'));
                (name, argument, used) = fits ? (first, which, 2) : (null, null, 0);
            }
            if (name is null && !incomplete && first == "g" && i + 1 < keys.Count && GCommands.Contains(keys[i + 1]))
            {
                (name, used) = ("g" + keys[i + 1], 2);
            }
            if (name is null && !incomplete && first == "z" && i + 1 < keys.Count && FoldCommands.Contains(keys[i + 1]))
            {
                (name, used) = ("z" + keys[i + 1], 2);
            }
            if (name is null && !incomplete && first == "z" && i + 1 < keys.Count && ViewCommands.Contains(keys[i + 1]))
            {
                (name, used) = ("z" + keys[i + 1], 2);
            }
            if (name is null && !incomplete && first == "r")
            {
                if (i + 1 >= keys.Count)
                {
                    incomplete = true;
                    return null;
                }
                (name, argument, used) = (first, VimKeys.Typed(keys[i + 1], enterBreaks: true), 2);
                if (argument is null)
                {
                    return null;
                }
            }
            return name is null || i + used != keys.Count ? null : new Command([.. body, .. keys.Skip(i)], (int)count, register, null, name, argument);
        }
        body.AddRange(keys.Skip(i).Take(op.Length));
        i += op.Length;
        count = Multiply(count, CountAt(keys, ref i));
        // v, V or CTRL-V after the operator forces its motion, the last one typed taking it, a count after them too.
        string? forced = null;
        while (i < keys.Count && keys[i] is "v" or "V" or VimKeys.CtrlV)
        {
            forced = keys[i];
            i++;
        }
        if (forced is not null)
        {
            body.Add(forced);
            count = Multiply(count, CountAt(keys, ref i));
        }
        if (i >= keys.Count)
        {
            incomplete = true;
            return null;
        }
        body.AddRange(keys.Skip(i));
        string target = keys[i];
        string doubled = op.Length == 1 ? op : op[1..];
        if (target == doubled || (op.Length == 2 && target == "g" && i + 1 < keys.Count && keys[i + 1] == doubled))
        {
            int used = target == "g" ? 2 : 1;
            return i + used == keys.Count ? new Command(body, (int)count, register, op, "line", null) { Forced = forced } : null;
        }
        if (op.Length == 2 && target == "g" && i + 1 >= keys.Count)
        {
            incomplete = true;
            return null;
        }
        if (target is "i" or "a")
        {
            if (i + 1 >= keys.Count)
            {
                incomplete = true;
                return null;
            }
            return i + 2 == keys.Count ? new Command(body, (int)count, register, op, target, keys[i + 1]) { Forced = forced } : null;
        }
        (string? motion, string? arg, int took) = Motion(keys, i, out incomplete);
        return motion is null || i + took != keys.Count ? null : new Command(body, (int)count, register, op, motion, arg) { Forced = forced };
    }

    private static long Multiply(long count, long current) => current == 0 ? count : count == 0 ? current : Math.Min(count * current, int.MaxValue);

    /// <summary>The count typed from <paramref name="i"/> on, <paramref name="i"/> moved past it: 0 where none is (a 0 first
    /// is a motion, never a count), at most int.MaxValue.</summary>
    private static long CountAt(List<string> keys, ref int i)
    {
        long count = 0;
        while (i < keys.Count && keys[i].Length == 1 && char.IsAsciiDigit(keys[i][0]) && (keys[i][0] != '0' || count > 0))
        {
            count = Math.Min(count * 10 + (keys[i][0] - '0'), int.MaxValue);
            i++;
        }
        return count;
    }

    /// <summary>The motion the keys from <paramref name="at"/> make, the key it takes after it and how many keys it used.</summary>
    private static (string? Name, string? Argument, int Used) Motion(List<string> keys, int at, out bool incomplete)
    {
        incomplete = false;
        string key = keys[at];
        if (SingleMotions.Contains(key))
        {
            return (key, null, 1);
        }
        if (key is "[" or "]")
        {
            if (at + 1 >= keys.Count)
            {
                incomplete = true;
                return (null, null, 0);
            }
            string bracketed = key + keys[at + 1];
            return BracketMotions.Contains(bracketed) ? (bracketed, null, 2) : (null, null, 0);
        }
        if (key is "g" or "z" or "f" or "F" or "t" or "T" or "'" or "`")
        {
            if (at + 1 >= keys.Count)
            {
                incomplete = true;
                return (null, null, 0);
            }
            if (key is "g" or "z")
            {
                return (key == "g" ? GMotions : FoldMotions).Contains(keys[at + 1]) ? (key + keys[at + 1], null, 2) : (null, null, 0);
            }
            if (key is "'" or "`")
            {
                return keys[at + 1].Length == 1 ? (key, keys[at + 1], 2) : (null, null, 0);
            }
            return VimKeys.Typed(keys[at + 1]) is { } typed ? (key, typed, 2) : (null, null, 0);
        }
        return (null, null, 0);
    }

    private VimResult Run(Command command, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        int n = Math.Max(command.Count, 1);
        int[]? aims = wantedFor is { } known && known.SameAs(selections) ? wanted : null;
        runAims = aims is null ? null : (selections, aims);
        if (command is not { Operator: null, Name: "j" or "k" or "$" or "m" })
        {
            // Any other command but setting a mark sets the column j and k aim for afresh, even where the caret stays.
            wantedFor = null;
        }
        changeExtent = null;
        if (command.Operator is { } op)
        {
            // An operator's j or k aims at the column the caret's own j and k aim at.
            operatorAim = aims is [int aim] && selections.Count == 1 ? aim : replaying ? againAim : null;
            try
            {
                return Operate(command, op, text, selections, view);
            }
            finally
            {
                operatorAim = null;
            }
        }
        if (view.Refuses is { } why && (Changing.Contains(command.Name) || command.Name == "." && lastChange is not null))
        {
            return Refused(why);
        }
        switch (command.Name)
        {
            case "v":
                return EnterVisual(VimMode.Visual, command.Count, text, selections, view, aims);
            case "V":
                return EnterVisual(VimMode.VisualLine, command.Count, text, selections, view, aims);
            case VimKeys.CtrlV:
                return EnterVisual(VimMode.VisualBlock, command.Count, text, selections, view, aims);
            case "gv":
                return Reselect(text, view);
            case "zo" or "zO" or "zc" or "zC" or "za" or "zA" or "zv" or "zR" or "zM" or "zm" or "zr" or "zx" or "zX":
                return Folding(command, text, selections, view, aims);
            case var moving when MovesView(moving):
                return Viewed(command, text, selections, view, aims);
            case "gJ":
                // Vim's undo of a join, a put or an opened line goes back to the caret it began from.
                undoCursor = commandCaret;
                return Joined(command, Join(text, selections, n, view, spaced: false), text, selections);
            case "R":
                return EnterReplace(command, text, selections, view);
            case "@" when command.Argument == ":":
                return Registers.LastCommand is { } again ? Ex(again, text, selections, view) : Said(VimWords.NoPreviousCommandLine);
            case "q" or "@":
                return Macro(command);
            case "m":
                return SetMark(command, text, selections, view);
            case VimKeys.CtrlO:
                return Asked(VimRequestKind.Older) with { Request = new VimRequest(VimRequestKind.Older, Count: n) };
            case VimKeys.CtrlI or VimKeys.Tab:
                return Asked(VimRequestKind.Newer) with { Request = new VimRequest(VimRequestKind.Newer, Count: n) };
            case VimKeys.CtrlD or VimKeys.CtrlU:
                return Scrolled(text, selections, command.Count, command.Name == VimKeys.CtrlD, view);
            case VimKeys.CtrlE or VimKeys.CtrlY:
                return ScrolledLines(text, selections, n, command.Name == VimKeys.CtrlE, view);
            case VimKeys.CtrlF or VimKeys.CtrlB:
                return Paged(text, selections, n, command.Name == VimKeys.CtrlF, view);
            case VimKeys.CtrlL:
                // Nothing to redraw: the editor draws what changes.
                return VimResult.Held;
            case VimKeys.CtrlA or VimKeys.CtrlX:
                if (AddedTo(text, selections, command.Name == VimKeys.CtrlA ? n : -n) is not { } added)
                {
                    // One that finds no number is the change . makes again all the same, as Vim's.
                    Remember(command);
                    return VimResult.Held;
                }
                return Changed(command, added);
            case "j" or "k" or "gj" or "gk" when command.Operator is null:
                return Vertically(text, selections, command.Name is "j" or "gj" ? n : -n, command.Name.StartsWith('g'), view);
            case "x":
                return Operate(command with { Name = "l" }, "d", text, selections, view);
            case "X":
                return Operate(command with { Name = "h" }, "d", text, selections, view);
            case "D":
                return Operate(command with { Name = "$" }, "d", text, selections, view);
            case "C":
                return Operate(command with { Name = "$" }, "c", text, selections, view);
            case "s":
                return Operate(command with { Name = "l" }, "c", text, selections, view);
            case "S":
                return Operate(command with { Name = "line" }, "c", text, selections, view);
            case "Y":
                operatorAim = aims is [int yanked] && selections.Count == 1 ? yanked : null;
                try
                {
                    return Operate(command with { Name = "line" }, "y", text, selections, view);
                }
                finally
                {
                    operatorAim = null;
                }
            case "i":
                return Insert(text, selections, command, "i", view);
            case "a":
                return Insert(text, selections.With(s => Selection.At(Math.Min(TextNavigation.NextGrapheme(text, s.Caret), VimMotions.LineOf(text, s.Caret).End))), command, "a", view);
            case "I":
                return Insert(text, selections.With(s => Selection.At(TextNavigation.IndentEnd(text, VimMotions.LineOf(text, s.Caret)))), command, "I", view);
            case "gI":
                return Insert(text, selections.With(s => Selection.At(VimMotions.LineOf(text, s.Caret).Start)), command, "gI", view);
            case "gi":
                // Where insert mode last stopped (the mark ^), else at the caret; . types again at its caret, as i.
                return Insert(text, view.Mark('^', text) is { } stopped ? SelectionSet.Single(stopped) : selections, command with { Keys = ["i"] }, "i", view);
            case "A":
                return Insert(text, selections.With(s => Selection.At(VimMotions.LineOf(text, s.Caret).End)), command, "A", view);
            case "o" or "O":
                undoCursor = commandCaret;
                // A closed fold is one line: o opens below the last line it hides, O above the line it shows on.
                SelectionSet opening = selections.With(s => Shown(text.GetLineFromOffset(s.Caret)) is var (first, last) && last > first
                    ? Selection.At(command.Name == "o" ? text.GetLine(last).End : text.GetLineStart(first)) : s);
                EditPlan opened = TextEditing.StartNewLine(text, opening, view.LineEnding, view.Indent, above: command.Name == "O", view.Markup);
                if (opening.Count == 1)
                {
                    // Vim's undo keeps none of the lines about the new ones, which its undo takes and its redo puts.
                    int made = text.GetLineFromOffset(opening.Primary.Caret) + (command.Name == "o" ? 1 : 0);
                    undoLines = new UndoLines(made, made - 1);
                }
                return InsertAfter(text, command.Name == "o" && opened.Edits is [{ } one] ? opened with { Edits = [BelowEmptyLine(text, one, view.LineEnding)] } : opened,
                    command, command.Name);
            case "u":
                return new VimResult(true, Action: EditorActions.Undo, Repeat: Math.Min(n, MostRepeated));
            case "p" or "P" or "gp" or "gP":
                undoCursor = commandCaret;
                return Put(command, text, selections, view);
            case ".":
                againToEnd = aims is { Length: > 0 } aimed && aimed.All(a => a == int.MaxValue);
                againAim = aims is [int aimedAt] && selections.Count == 1 ? aimedAt : null;
                return Again(command.Count, text, selections, view);
            case "r":
                EditPlan? replaced = Replace(text, selections, n, command.Argument!, view);
                if (replaced is { Edits: [{ } put, ..] })
                {
                    TextSnapshot after = text.Apply(replaced.Edits);
                    // [ where it began, ] and . on its last; a break's ] after the new line's indent, its . there where that indent went alone.
                    bool broke = command.Argument == "\n";
                    int last = broke ? put.Start + put.Text.Length : put.Start + put.Text.Length - command.Argument!.Length;
                    LandAt('[', after, put.Start);
                    LandAt(']', after, last);
                    LineSpan on = VimMotions.LineOf(text, put.Start);
                    bool unindented = broke && Math.Min(TextNavigation.IndentEnd(text, on), put.Start) > on.Start
                        && VimMotions.Repeated(n, put.Start, p => TextNavigation.NextGrapheme(text, p)) >= on.End;
                    LandAt('.', after, broke && !unindented ? put.Start : last);
                    if (broke)
                    {
                        // r with a line break stops as insert mode does, where its new line's text begins.
                        Stopped(after, SelectionSet.Single(last));
                    }
                }
                return Changed(command, replaced);
            case "J":
                undoCursor = commandCaret;
                return Joined(command, Join(text, selections, n, view, spaced: true, Options.JoinSpaces), text, selections);
            case "~":
                undoCursor = commandCaret;
                return Changed(command, Toggle(text, selections, n));
        }
        return MoveTo(command, text, selections, view);
    }

    /// <summary>Lines put below an empty line (o's, :t's) put in after that line's break, the same text, so what keeps to
    /// the empty line (a mark) stays on it as lines put above the next go before that line.</summary>
    private static TextEdit BelowEmptyLine(TextSnapshot text, TextEdit put, string eol) =>
        put.Length == 0 && put.Text.StartsWith(eol, StringComparison.Ordinal) && VimMotions.LineOf(text, put.Start) is { Length: 0 } line
            && line.Start == put.Start && line.BreakLength == eol.Length && text.GetText(line.End, line.BreakLength) == eol
            ? new TextEdit(line.EndIncludingBreak, 0, put.Text[eol.Length..] + eol)
            : put;

    /// <summary>J or gJ done. Lines joined are kept for . as a count of that many, fewer than asked where the text ended
    /// first; on the last line, with nothing below to join, a count past two takes each caret to its line's start (but
    /// for such a J made again by . with no count), a step of undo of nothing, and is kept for . without its count, as J
    /// alone, and any smaller count fails.</summary>
    private VimResult Joined(Command command, EditPlan? plan, TextSnapshot text, SelectionSet selections)
    {
        int asked = Math.Max(command.Count, 2);
        if (plan is not null)
        {
            int first = text.GetLineFromOffset(selections.Primary.Caret);
            int joined = Math.Max(2, Math.Min(asked, VimMotions.LastLine(text, breakEnds) - first + 1));
            if (replaying && lastChange is { } again)
            {
                // Made again with a count past the text's end, . keeps the lines it joined.
                lastChange = again with { Count = joined < asked ? joined : again.Count, JoinedNothing = false };
            }
            return Changed(joined < asked ? command with { Count = joined } : command, plan);
        }
        if (asked <= 2)
        {
            return VimResult.Held;
        }
        bool stays = replaying && !replayingCounted && lastChange is { JoinedNothing: true };
        // Joining nothing is a change of nothing, a step of undo all the same.
        stepTaken = true;
        Remember(command with { Count = 0 });
        lastChange = lastChange is null ? null : lastChange with { JoinedNothing = true };
        return new VimResult(true, stays ? selections : selections.With(s => Selection.At(VimMotions.LineOf(text, s.Caret).Start)));
    }

    /// <summary>A change made, kept for . to make again and a step of undo whatever it changed; nothing changed where
    /// there is no plan.</summary>
    private VimResult Changed(Command command, EditPlan? plan)
    {
        if (plan is null)
        {
            return VimResult.Held;
        }
        Remember(command);
        stepTaken = true;
        return new VimResult(true, Edits: [plan]);
    }

    private VimResult MoveTo(Command command, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        int[] aims = [.. selections.Items.Select(s => AimOf(text, s.Caret, view.Indent.TabWidth))];
        bool any = false;
        SelectionSet moved = selections.With(s =>
        {
            if (Target(command, text, s.Caret, operating: false, view) is not { } target)
            {
                return s;
            }
            any = true;
            int landed = Settled(text, target.Offset, breakEnds);
            OpenLanded(command.Name, text, s.Caret, landed, view);
            return Selection.At(landed);
        });
        if (!any)
        {
            // A $ cut short aims j and k at the line's end all the same.
            return command.Name == "$" ? Aimed(selections, [.. Enumerable.Repeat(int.MaxValue, selections.Count)]) : VimResult.Held;
        }
        // $ aims j and k at each line's end, and | at the column it asked for, however short the line.
        VimResult result = command.Name switch
        {
            "$" => Aimed(moved, [.. Enumerable.Repeat(int.MaxValue, moved.Count)]),
            "|" => Aimed(moved, [.. Enumerable.Repeat(Math.Max(command.Count, 1) - 1, moved.Count)]),
            _ when KeepsColumn(command) => Aimed(moved, aims),
            _ => new VimResult(true, moved),
        };
        int from = selections.Primary.Caret;
        if (Jumping.Contains(command.Name) && moved.Primary.Caret != from)
        {
            SetJumpMark(from, text, view);
            result = result with { JumpedFrom = from };
        }
        return result;
    }

    /// <summary>The motions that open a closed fold they leave a cursor in, as Vim's 'foldopen' does by default (horizontal
    /// moves, sentences, paragraphs and sections, marks and searches); not j, k, G and the other moves across lines, nor
    /// |, g_, ge and gE.</summary>
    private static readonly HashSet<string> Opening = ["h", "l", " ", VimKeys.Backspace, "0", "^", "$", "f", "t", "F", "T", ";", ",", "(", ")", "{", "}",
        "[[", "]]", "[]", "][", "[{", "]}", "[(", "])", "'", "`", "n", "N", "*", "#", "g*", "g#"];

    /// <summary>The motions that open a closed fold they leave a cursor in only where they began outside it.</summary>
    private static readonly HashSet<string> OpeningFromOutside = ["w", "W", "e", "E", "b", "B", "%"];

    /// <summary>Opens the closed fold a motion took a cursor to from <paramref name="from"/>, where the motion opens one.</summary>
    private void OpenLanded(string motion, TextSnapshot text, int from, int to, IVimView view)
    {
        // Keys a macro or :normal presses open none, as Vim's 'foldopen' passes over keys not typed.
        if (folded.Count == 0 || Playing)
        {
            return;
        }
        (int first, int last) = Shown(text.GetLineFromOffset(Math.Min(to, text.Length)));
        if (last > first && (Opening.Contains(motion) || (OpeningFromOutside.Contains(motion) && Shown(text.GetLineFromOffset(Math.Min(from, text.Length))).First != first)))
        {
            view.OpenFold(text, first);
        }
    }

    /// <summary>Where a motion takes a caret, and how an operator takes the text to there; null where it cannot move.</summary>
    private VimTarget? Target(Command command, TextSnapshot text, int caret, bool operating, IVimView view)
    {
        int count = command.Count;
        int n = Math.Max(count, 1);
        string? argument = command.Argument;
        switch (command.Name)
        {
            case "h":
                // Under an operator, h at the line's start and l at its end take nothing rather than fail.
                return VimMotions.Left(text, caret, n, crossing: false) ?? (operating ? new VimTarget(caret, VimMotionKind.Exclusive) : null);
            case VimKeys.Backspace:
                return VimMotions.Left(text, caret, n, crossing: true);
            case "l":
                return VimMotions.Right(text, caret, n, crossing: false, operating, breakEnds) ?? (operating ? new VimTarget(caret, VimMotionKind.Exclusive) : null);
            case " ":
                return VimMotions.Right(text, caret, n, crossing: true, operating, breakEnds);
            case "0":
                return new VimTarget(VimMotions.LineOf(text, caret).Start, VimMotionKind.Exclusive);
            case "^":
                return new VimTarget(Settled(text, TextNavigation.IndentEnd(text, VimMotions.LineOf(text, caret)), breakEnds), VimMotionKind.Exclusive);
            case "$":
                return VimMotions.LineEnd(text, caret, n, breakEnds);
            case "|":
                return new VimTarget(VimMotions.OffsetAtColumn(text, text.GetLineFromOffset(caret), n - 1, view.Indent.TabWidth), VimMotionKind.Exclusive);
            case "w" or "W":
                // Under an operator, w from an empty last line takes nothing rather than fail.
                return VimMotions.WordStart(text, caret, n, command.Name == "W", operating, breakEnds, folded)
                    ?? (operating && VimMotions.LineOf(text, caret) is { Length: 0 } empty && empty.Line == VimMotions.LastLine(text, breakEnds)
                        ? new VimTarget(caret, VimMotionKind.Exclusive) : null);
            case "b" or "B":
                VimTarget? before = VimMotions.WordBack(text, caret, n, command.Name == "B", out bool startedOut, folded);
                if (operating && startedOut)
                {
                    // A count the text's empty first line cuts short fails the operator, the caret left where it ran out.
                    ranOutAt = before?.Offset ?? caret;
                    return null;
                }
                return before;
            case "e" or "E":
                return VimMotions.WordEnd(text, caret, n, command.Name == "E", breakEnds, operating, folded);
            case "ge" or "gE":
                VimTarget? back = VimMotions.WordEndBack(text, caret, n, command.Name == "gE", out bool ranOut);
                if (operating && ranOut)
                {
                    // A count the text's start cuts short fails the operator, the caret left where it ran out.
                    ranOutAt = back?.Offset;
                    return null;
                }
                return back;
            case "gg":
                return KeptLine(text, count == 0 ? 0 : Math.Min(count - 1, VimMotions.LastLine(text, breakEnds)), caret, operating, view);
            case "G":
                return KeptLine(text, count == 0 ? VimMotions.LastLine(text, breakEnds) : Math.Min(count - 1, VimMotions.LastLine(text, breakEnds)), caret, operating, view);
            case "j" or "k" or "+" or "-" or VimKeys.Enter or "_":
                long lines = command.Name switch { "j" or "+" or VimKeys.Enter => n, "_" => n - 1, _ => -n };
                if (VimMotions.LinesAway(text, caret, lines, breakEnds, folded) is not { } line)
                {
                    return null;
                }
                // j and k keep the caret's column, the others go to the line's first non-blank.
                return command.Name is "j" or "k"
                    ? new VimTarget(VimMotions.OffsetAtColumn(text, line, operating && operatorAim is { } aim ? aim : AimFrom(text, caret, view.Indent.TabWidth), view.Indent.TabWidth),
                        VimMotionKind.Linewise)
                    : Line(text, line);
            case "gj" or "gk":
                int row = view.RowsAway(text, caret, command.Name == "gj" ? n : -n);
                return row == caret ? null : new VimTarget(row, VimMotionKind.Exclusive);
            case "g_":
                if (n > 1 && text.GetLineFromOffset(caret) >= VimMotions.LastLine(text, breakEnds))
                {
                    return null;
                }
                int last = (int)Math.Min(text.GetLineFromOffset(caret) + (long)n - 1, VimMotions.LastLine(text, breakEnds));
                LineSpan span = text.GetLine(last);
                int end = span.End;
                while (end > span.Start && text[end - 1] is ' ' or '\t')
                {
                    end--;
                }
                return new VimTarget(Settled(text, Math.Max(span.Start, VimMotions.StepBack(text, end)), breakEnds), VimMotionKind.Inclusive);
            case "f" or "F" or "t" or "T":
                lastFind = (argument!, command.Name is "F" or "T", command.Name is "t" or "T");
                return VimMotions.Find(text, caret, n, argument!, command.Name is "F" or "T", command.Name is "t" or "T", again: false);
            case ";" or ",":
                return lastFind is { } find ? VimMotions.Find(text, caret, n, find.Target, find.Back != (command.Name == ","), find.Till, again: true) : null;
            case "%":
                // With a count, to that much of the way through the file, its column kept.
                return count > 0 && VimMotions.MatchPair(text, caret, count, breakEnds) is { } matched
                    ? KeptLine(text, text.GetLineFromOffset(matched.Offset), caret, operating, view) : VimMotions.MatchPair(text, caret, count, breakEnds);
            case "{" or "}":
                return VimMotions.Paragraph(text, caret, n, command.Name == "}", breakEnds, folded);
            case "[[" or "]]" or "[]" or "][":
                return VimMotions.Section(text, caret, n, forward: command.Name[0] == ']', closing: command.Name is "[]" or "][", operating,
                    casing: command.Operator is "g~" or "gu" or "gU" && command.Forced is null, breakEnds);
            case "zj" or "zk":
                // To a fold's first line's start or the last line's of the one before, a closed fold's first line there.
                return FoldStep(text, caret, n, down: command.Name == "zj", view) is { } stepped
                    ? new VimTarget(text.GetLineStart(Shown(stepped).First), VimMotionKind.Linewise) : null;
            case "[z" or "]z":
                return FoldEdge(text, caret, n, end: command.Name == "]z", view) is { } edge ? new VimTarget(text.GetLineStart(edge), VimMotionKind.Exclusive) : null;
            case "[{" or "]}" or "[(" or "])":
                return VimMotions.Unmatched(text, caret, n, command.Name[1] is '{' or '}' ? '{' : '(', command.Name[1] is '{' or '}' ? '}' : ')', forward: command.Name[0] == ']');
            case "(" or ")":
                return VimMotions.Sentence(text, caret, n, command.Name == ")", breakEnds);
            case "n" or "N":
                return SearchTarget(text, caret, n, reverse: command.Name == "N");
            case "*" or "#" or "g*" or "g#":
                return WordSearch(text, caret, n, back: command.Name.EndsWith('#'), whole: !command.Name.StartsWith('g'));
            case "'" or "`":
                return MarkTarget(text, argument!, exact: command.Name == "`", view);
            case "H" or "M" or "L":
                VimScreenLine at = command.Name switch { "H" => VimScreenLine.Top, "L" => VimScreenLine.Bottom, _ => VimScreenLine.Middle };
                return KeptLine(text, Math.Clamp(LineKept(text, at, n, view), 0, VimMotions.LastLine(text, breakEnds)), caret, operating, view);
        }
        return null;
    }

    /// <summary>The closed fold a caret stands in, from its first line's start to its last line's last character, which
    /// words take as their first; null outside one.</summary>
    private (int Start, int Last)? FoldUnit(TextSnapshot text, int caret)
    {
        (int first, int last) = Shown(text.GetLineFromOffset(Math.Min(caret, text.Length)));
        return last > first ? (text.GetLineStart(first), LastCharacter(text, last)) : null;
    }

    /// <summary>An object's text with a closed fold at its start taken whole from its first line's start, and one at its
    /// end to its last line's end, but for an exclusive end at a later line's start, which ends at the line before
    /// whatever folds it, as do lines made whole of one; paragraphs' lines take a fold at either end. An object of
    /// nothing is as it is.</summary>
    private VimSpan Unfolded(TextSnapshot text, VimSpan span, bool paragraphs)
    {
        if (folded.Count == 0 || (!span.Linewise && span.End <= span.Start))
        {
            return span;
        }
        (int first, int firstLast) = Shown(text.GetLineFromOffset(span.Start));
        int start = firstLast > first ? text.GetLineStart(first) : span.Start;
        if (span.Linewise)
        {
            return span with { Start = start, End = paragraphs ? text.GetLineStart(Shown(text.GetLineFromOffset(span.End)).Last) : span.End };
        }
        LineSpan endLine = VimMotions.LineOf(text, span.End);
        if (span.End == endLine.Start && endLine.Line > text.GetLineFromOffset(span.Start))
        {
            return span with { Start = start };
        }
        (int lastFirst, int last) = Shown(text.GetLineFromOffset(span.End - 1));
        return span with { Start = start, End = last > lastFirst ? Math.Max(span.End, text.GetLine(last).End) : span.End };
    }

    /// <summary>A line's last character, its start where it is empty.</summary>
    private static int LastCharacter(TextSnapshot text, int line) => text.GetLine(line) is var span && span.Length > 0 ? VimMotions.StepBack(text, span.End) : span.Start;

    /// <summary>A line's first non-blank, a closed fold's first line's for any line of it.</summary>
    private VimTarget Line(TextSnapshot text, int line) => new(VimMotions.FirstNonBlank(text, Shown(line).First, breakEnds), VimMotionKind.Linewise);

    /// <summary>The motions that take a caret to a line keeping its column, as Neovim's 'nostartofline' has them: G, gg, H,
    /// M, L and % with a count.</summary>
    private static bool KeepsColumn(Command command) => command.Name is "G" or "gg" or "H" or "M" or "L" || command is { Name: "%", Count: > 0 };

    /// <summary>A line reached keeping the caret's column (<see cref="KeptColumn"/>), linewise: an operator's j and k aim
    /// where it has one.</summary>
    private VimTarget KeptLine(TextSnapshot text, int line, int caret, bool operating, IVimView view) =>
        new(KeptColumn(text, line, operating && operatorAim is { } aim ? aim : AimOf(text, caret, view.Indent.TabWidth), view.Indent.TabWidth), VimMotionKind.Linewise);

    /// <summary>Where a caret lands on a line G, gg, H, M, L, a count's %, a line's address, :m, :t, a linewise d and
    /// &lt;, &gt; and = take it, as Neovim's 'nostartofline' leaves it: at the column j and k aim for, on a short line's
    /// last character, at its end after $; a closed fold's first line for any line of it.</summary>
    private int KeptColumn(TextSnapshot text, int line, int aim, int tabWidth) => AtColumn(text, Shown(line).First, aim, tabWidth, breakEnds);

    /// <summary>Where a normal-mode caret stands on a line at a column j and k aim for: on a short line's last character, at
    /// its end for <see cref="int.MaxValue"/> ($).</summary>
    public static int AtColumn(TextSnapshot text, int line, int aim, int tabWidth, bool breakEnds) =>
        Settled(text, aim == int.MaxValue ? text.GetLine(line).End : VimMotions.OffsetAtColumn(text, line, aim, tabWidth), breakEnds);

    /// <summary>The column a linewise d, &lt;, &gt; or = from a caret keeps, as Neovim's 'nostartofline' keeps it: the visual
    /// cursor's for a stretch of visual mode, else an operator's j and k aim, else the caret's own.</summary>
    private int LinewiseAim(TextSnapshot text, Stretch stretch, int caret, int tabWidth) =>
        stretch.Aim >= 0 ? stretch.Aim : operatorAim ?? AimOf(text, caret, tabWidth);

    /// <summary><see cref="Stretch.Aim"/> for :d's lines, which leaves the caret on the line's first non-blank whatever the
    /// column, as Vim's :d does.</summary>
    private const int FirstNonBlankAim = -2;

    /// <summary>The column j and k aimed a caret the command began at at; null where they aimed it at none, the caret's
    /// own standing for it until it moves.</summary>
    private int? AimedAt(int caret)
    {
        if (runAims is var (carets, columns))
        {
            for (int i = 0; i < carets.Count && i < columns.Length; i++)
            {
                if (carets.Items[i].Caret == caret)
                {
                    return columns[i];
                }
            }
        }
        return null;
    }

    /// <summary>The column j and k aim for from a caret the command began at: the one they aimed it at, else its own.</summary>
    private int AimOf(TextSnapshot text, int caret, int tabWidth) => AimedAt(caret) ?? AimFrom(text, caret, tabWidth);

    /// <summary>The column within <paramref name="line"/> a column j and k aim for stands at: its end for
    /// <see cref="int.MaxValue"/> ($), or where the line is shorter.</summary>
    private static int ColumnOn(TextSnapshot text, int line, int aim, int tabWidth) =>
        (aim == int.MaxValue ? text.GetLine(line).End : VimMotions.OffsetAtColumn(text, line, aim, tabWidth)) - text.GetLineStart(line);

    private VimResult Vertically(TextSnapshot text, SelectionSet selections, int lines, bool rows, IVimView view)
    {
        int tab = view.Indent.TabWidth;
        if (rows)
        {
            SelectionSet stepped = selections.With(s => Selection.At(Settled(text, view.RowsAway(text, s.Caret, lines), breakEnds)));
            return stepped.SameAs(selections) ? VimResult.Held : new VimResult(true, stepped);
        }
        int[] columns = wantedFor is { } known && known.SameAs(selections) ? wanted : [.. selections.Items.Select(s => AimFrom(text, s.Caret, tab))];
        List<Selection> moved = [];
        for (int i = 0; i < selections.Count; i++)
        {
            int caret = selections.Items[i].Caret;
            moved.Add(VimMotions.LinesAway(text, caret, lines, breakEnds, folded) is { } line
                ? Selection.At(columns[i] == int.MaxValue ? Settled(text, text.GetLine(line).End, breakEnds) : VimMotions.OffsetAtColumn(text, line, columns[i], tab))
                : selections.Items[i]);
        }
        SelectionSet result = SelectionSet.Create(moved, selections.PrimaryIndex);
        return result.SameAs(selections) ? VimResult.Held : Aimed(result, columns);
    }

    /// <summary>CTRL-D and CTRL-U: the view scrolled down or up by 'scroll' lines, half the rows it shows until a count sets
    /// it, and each caret as many lines on, its column kept as Neovim's 'nostartofline' keeps it; held where a caret is on
    /// the last line (the first for CTRL-U).</summary>
    private VimResult Scrolled(TextSnapshot text, SelectionSet selections, int count, bool down, IVimView view)
    {
        int lines = ScrollLines(text, count, view);
        if (selections.Items.Any(s => VimMotions.LinesAway(text, s.Caret, down ? 1 : -1, breakEnds, folded) is null))
        {
            return VimResult.Held;
        }
        int tab = view.Indent.TabWidth;
        int[] aims = [.. selections.Items.Select(s => AimOf(text, s.Caret, tab))];
        SelectionSet moved = selections.With(s => Selection.At(KeptColumn(text, VimMotions.LinesAway(text, s.Caret, down ? lines : -lines, breakEnds, folded)!.Value, AimOf(text, s.Caret, tab), tab)));
        view.Scroll(down ? lines : -lines);
        return Aimed(moved, aims);
    }

    /// <summary>CTRL-E and CTRL-Y: the view scrolled <paramref name="lines"/> rows down or up, the carets left where they
    /// are while their line stays shown, else taken to the top (the bottom for CTRL-Y) line shown at the column j and k
    /// aim for.</summary>
    private VimResult ScrolledLines(TextSnapshot text, SelectionSet selections, int lines, bool down, IVimView view)
    {
        view.Scroll(down ? lines : -lines);
        int line = text.GetLineFromOffset(selections.Primary.Caret);
        int top = LineKept(text, VimScreenLine.Top, 1, view);
        int foot = LineKept(text, VimScreenLine.Bottom, 1, view);
        return line < top ? Vertically(text, selections, ShownLinesBetween(line, top), rows: false, view)
            : line > foot ? Vertically(text, selections, -ShownLinesBetween(line, foot), rows: false, view) : VimResult.Held;
    }

    /// <summary>CTRL-F and CTRL-B: the view scrolled a page down or up for each of <paramref name="pages"/>, two lines
    /// kept in sight of the page left (to the text's last line alone at the top where its end is shown), and the caret on
    /// the top (the bottom for CTRL-B) line shown, its column kept as Neovim's 'nostartofline' keeps it; held where the
    /// view cannot go.</summary>
    private VimResult Paged(TextSnapshot text, SelectionSet selections, int pages, bool down, IVimView view)
    {
        int last = VimMotions.LastLine(text, breakEnds);
        int top = view.LineShown(text, VimScreenLine.Top, 1);
        if (down ? top >= last : top == 0)
        {
            return VimResult.Held;
        }
        int page = view.PageRows(text, down);
        long rows = view.LineShown(text, VimScreenLine.Bottom, 1) >= last && down ? text.LineCount : (long)page * pages;
        view.Scroll((int)Math.Min(rows, text.LineCount) * (down ? 1 : -1));
        int edge = LineKept(text, down ? VimScreenLine.Top : VimScreenLine.Bottom, 1, view);
        int aim = AimOf(text, selections.Primary.Caret, view.Indent.TabWidth);
        return Aimed(SelectionSet.Single(KeptColumn(text, Math.Min(edge, last), aim, view.Indent.TabWidth)), [aim]);
    }

    /// <summary>How many lines Vim mode counts from one line to another, a closed fold's lines one.</summary>
    private int ShownLinesBetween(int from, int to)
    {
        (int low, int high) = from <= to ? (from, to) : (to, from);
        int hidden = folded.Sum(f => Math.Max(0, Math.Min(f.Last, high) - Math.Max(f.First, low + 1) + 1));
        return high - low - hidden;
    }

    /// <summary>CTRL-A and CTRL-X: the number at or after each caret on its line (<see cref="VimNumbers"/>) with
    /// <paramref name="amount"/> added, the caret on its last character, [ where the first began, ] on the last one's
    /// last character and . at its line's start; null where no caret has a number to its right.</summary>
    private EditPlan? AddedTo(TextSnapshot text, SelectionSet selections, long amount)
    {
        List<TextEdit> edits = [];
        foreach (Selection s in selections.Items)
        {
            LineSpan line = VimMotions.LineOf(text, s.Caret);
            string written = text.GetText(line.Start, line.Length);
            if (VimNumbers.AtCursor(written, s.Caret - line.Start) is not { } number
                || (edits.Count > 0 && edits[^1].End > line.Start + number.Start))
            {
                continue;
            }
            edits.Add(new TextEdit(line.Start + number.Start, number.End - number.Start, VimNumbers.Added(written, number, amount)));
        }
        if (edits.Count == 0)
        {
            return null;
        }
        TextSnapshot after = text.Apply(edits);
        List<Selection> carets = [];
        int moved = 0;
        foreach (TextEdit edit in edits)
        {
            carets.Add(Selection.At(edit.Start + moved + edit.Text.Length - 1));
            moved += edit.Text.Length - edit.Length;
        }
        LandAt('[', after, edits[0].Start);
        LandAt(']', after, carets[^1].Caret);
        LandAt('.', after, after.GetLineStart(after.GetLineFromOffset(edits[0].Start)));
        return new EditPlan(edits, SelectionSet.Create(carets, Math.Min(selections.PrimaryIndex, carets.Count - 1)), EditKind.Other);
    }

    /// <summary>The lines CTRL-D and CTRL-U go: Vim's 'scroll', which a count given either sets, else half the rows shown.</summary>
    private int ScrollLines(TextSnapshot text, int count, IVimView view)
    {
        if (count > 0)
        {
            scrollLines = count;
        }
        return scrollLines ?? Math.Max(1, view.RowsShown(text) / 2);
    }

    /// <summary>The column j and k aim for from a caret that aims for none yet: its own, but the first on a closed fold's
    /// line, which shows its caret there as a whole.</summary>
    private int AimFrom(TextSnapshot text, int caret, int tabWidth) =>
        Shown(text.GetLineFromOffset(caret)) is var (first, last) && last > first ? 0 : CaretColumn(text, caret, tabWidth);

    /// <summary>The display column a normal-mode caret stands at: a tab's last cell, as its block is drawn over the tab.</summary>
    private static int CaretColumn(TextSnapshot text, int caret, int tabWidth)
    {
        int column = TextNavigation.VisualColumn(text, caret, tabWidth);
        return caret < text.Length && text[caret] == '\t' ? TextNavigation.VisualColumn(text, caret + 1, tabWidth) - 1 : column;
    }

    private VimResult Aimed(SelectionSet moved, int[] columns)
    {
        bool kept = moved.Count == columns.Length;
        wantedFor = kept ? moved : null;
        wanted = kept ? columns : [];
        return new VimResult(true, moved);
    }

    /// <summary>The text an operator takes at one caret, from a motion, a text object or the operator doubled, where a
    /// yank or a change of case over whole lines leaves the caret, and whether it takes the character it ends on (an
    /// inclusive motion, or a word object); null where the motion fails or there is no such object.</summary>
    private (VimSpan Span, int Landing, bool Inclusive)? SpanOf(Command command, string op, TextSnapshot text, int caret, IVimView view)
    {
        ranOutAt = null;
        reachedPast = null;
        madeLinewise = false;
        int n = Math.Max(command.Count, 1);
        if (command.Forced is "v" or "V")
        {
            // A motion forced characterwise turns linewise to exclusive and inclusive and exclusive round; forced linewise it takes its lines.
            return Unforced(command, op, text, caret, view) is ({ } from, { } to)
                ? MotionSpan(command, op, text, from, view, command.Forced == "V" ? to with { Kind = VimMotionKind.Linewise }
                    : to with { Kind = to.Kind == VimMotionKind.Exclusive ? VimMotionKind.Inclusive : VimMotionKind.Exclusive })
                : null;
        }
        if (command.Name == "line")
        {
            // A closed fold is one line, taken whole; the count goes on from its last.
            (int first, int own) = Shown(text.GetLineFromOffset(caret));
            if (n > 1 && own >= VimMotions.LastLine(text, breakEnds))
            {
                // Lines asked for below the last fail, as j would there.
                return null;
            }
            int last = n == 1 ? own : Shown(VimMotions.LinesAway(text, text.GetLineStart(first), n - 1, breakEnds, folded) ?? first).Last;
            // A change of case over one line goes to its first non-blank.
            int landing = own > first ? text.GetLineStart(first)
                : n == 1 && op != "y" ? Math.Min(caret, VimMotions.FirstNonBlank(text, first, breakEnds))
                : YankedFrom(command, text, caret, view);
            return (new VimSpan(text.GetLineStart(first), text.GetLineStart(last), true), landing, false);
        }
        if (command.Name is "i" or "a")
        {
            (bool inner, bool big, bool words) = (command.Name == "i", command.Argument == "W", command.Argument is "w" or "W");
            // Words from a closed fold take it whole as their first.
            (int Start, int Last)? unit = words ? FoldUnit(text, caret) : null;
            if (VimTextObjects.Of(text, caret, command.Argument!, inner, n, breakEnds, unit) is not { } around)
            {
                ranOutAt = words ? VimTextObjects.WordsRanOut(text, caret, n, inner, big, breakEnds, unit) : null;
                return null;
            }
            VimSpan found = Unfolded(text, around, paragraphs: command.Argument == "p");
            // A sentence or words taken as whole lines still leave a yank or a change of case where they began.
            VimSpan taken = command.Argument == "s" ? VimTextObjects.EndingInFirstColumn(text, found) : found;
            madeLinewise = taken.Linewise && command.Argument is "{" or "}" or "(" or ")" or "[" or "]" or "<" or ">" or "b" or "B" or "s";
            int landing = words && found.Linewise ? VimTextObjects.WordsStart(text, caret, n, inner, big, breakEnds, unit) ?? found.Start : found.Start;
            // Words that end before their last place take an empty line's place no more than any other exclusive end.
            return (taken, landing, words && !VimTextObjects.WordsExclusive(text, caret, n, inner, big, breakEnds, unit));
        }
        (int caretFirst, int caretLast) = Shown(text.GetLineFromOffset(caret));
        if (op == "c" && command.Name is "w" or "W" && (caretLast > caretFirst || (caret < text.Length && VimMotions.KindAt(text, caret, bigWord: true) != 0)))
        {
            // cw on a word changes to its end, not the white after it; a closed fold is a word, and one it ends in is taken whole.
            bool big = command.Name == "W";
            int begin = caretLast > caretFirst ? text.GetLineStart(caretFirst) : caret;
            int end = caretLast > caretFirst ? LastCharacter(text, caretLast) : caret;
            for (int i = 0; i < n; i++)
            {
                bool atEnd = VimMotions.EndsRun(text, end, big);
                if (i > 0 || (!atEnd && caretLast == caretFirst))
                {
                    end = VimMotions.WordEnd(text, end, 1, big, breakEnds, folded: folded)?.Offset ?? end;
                }
            }
            end = Shown(text.GetLineFromOffset(end)) is var (endFirst, endLast) && endLast > endFirst ? LastCharacter(text, endLast) : end;
            // An end on an empty line takes nothing of it.
            return (new VimSpan(begin, end < VimMotions.LineOf(text, end).End ? TextNavigation.NextGrapheme(text, end) : end, false), begin, false);
        }
        return Target(command, text, caret, operating: true, view) is { } target ? MotionSpan(command, op, text, caret, view, target) : null;
    }

    /// <summary>Where a forced operator's motion, object or doubled operator begins and ends before the force turns it: the
    /// doubled operator as _ (to its last line's first non-blank, a yank's in the caret's column), an object from its start
    /// to its last character (to its end for a sentence or a quote short of its line's end, its last line's start for
    /// paragraphs, as walked for words), cw to its word's end, and a motion's end at a line's end from that line (w's last
    /// word, l from the last character) on its last character, inclusive; null where it fails.</summary>
    private (int From, VimTarget To)? Unforced(Command command, string op, TextSnapshot text, int caret, IVimView view)
    {
        int n = Math.Max(command.Count, 1);
        int tab = view.Indent.TabWidth;
        if (command.Name is "line" or "_")
        {
            if (VimMotions.LinesAway(text, caret, n - 1, breakEnds, folded) is not { } line)
            {
                return null;
            }
            // A yank's and a shift's end in the caret's column, as Neovim's 'nostartofline' keeps it; another's at the first non-blank.
            int to = op is not ("y" or ">" or "<") ? VimMotions.FirstNonBlank(text, line, breakEnds)
                : n == 1 && operatorAim is null ? caret : VimMotions.OffsetAtColumn(text, line, operatorAim is { } aim ? aim : AimFrom(text, caret, tab), tab);
            return (caret, new VimTarget(to, VimMotionKind.Linewise));
        }
        if (command.Name is "i" or "a")
        {
            // Words from a closed fold take it whole as their first, but as a block's corners.
            (int Start, int Last)? unit = command.Argument is "w" or "W" && command.Forced != VimKeys.CtrlV ? FoldUnit(text, caret) : null;
            if (VimTextObjects.Of(text, caret, command.Argument!, command.Name == "i", n, breakEnds, unit) is not { } found)
            {
                ranOutAt = command.Argument is "w" or "W" ? VimTextObjects.WordsRanOut(text, caret, n, command.Name == "i", command.Argument == "W", breakEnds, unit) : null;
                return null;
            }
            if (command.Argument is "w" or "W" && VimTextObjects.WordsTaken(text, caret, n, command.Name == "i", command.Argument == "W", breakEnds, unit) is var (start, end, before))
            {
                // Words go from the places walked over, their end at a later line's start as it is, for the force to turn.
                return (start, new VimTarget(end, before ? VimMotionKind.Exclusive : VimMotionKind.Inclusive));
            }
            LineSpan last = VimMotions.LineOf(text, found.End);
            if (command.Name == "i" && command.Argument is "(" or ")" or "b" or "{" or "}" or "B" or "[" or "]" or "<" or ">"
                && (found.Linewise || (found.End == last.End && found.End > found.Start && last.Line < VimMotions.LastLine(text, breakEnds))))
            {
                // An inner block over lines whose closing bracket opens its line ends where the line after its last line of text starts.
                return (found.Start, new VimTarget(last.EndIncludingBreak, VimMotionKind.Exclusive));
            }
            if (found.Linewise && command.Argument == "s")
            {
                // A sentence over whole lines (empty lines to the text's end) ends where the line after its last starts, exclusive.
                return (found.Start, new VimTarget(text.GetLine(text.GetLineFromOffset(found.End)).EndIncludingBreak, VimMotionKind.Exclusive));
            }
            if (found.Linewise)
            {
                return (found.Start, new VimTarget(found.End, VimMotionKind.Linewise));
            }
            if (command.Argument == "s" && found.EndKept && found.End > found.Start && VimMotions.LineOf(text, found.End) is var kept && kept.Start == found.End)
            {
                // Sentences whose end keeps the empty line it opens end where the line after it starts, exclusive.
                return (found.Start, new VimTarget(kept.EndIncludingBreak, VimMotionKind.Exclusive));
            }
            LineSpan lastLine = text.GetLine(VimMotions.LastLine(text, breakEnds));
            if (command.Argument == "s" && found.End >= lastLine.End && lastLine.Length > 0 && found.End > found.Start)
            {
                // A sentence ending the text ends on its last character.
                return (found.Start, new VimTarget(VimMotions.StepBack(text, lastLine.End), VimMotionKind.Inclusive));
            }
            if (command.Argument == "s" && found.End == found.Start && VimMotions.LastLine(text, breakEnds) == 0 && text.GetLine(0).Length == 0)
            {
                // A sentence on the text's one line, empty, takes its place as an inclusive end does, which the force turns.
                return (found.Start, new VimTarget(found.Start, VimMotionKind.Inclusive));
            }
            if (command.Argument is "\"" or "'" or "`" && found.End > found.Start && found.End == VimMotions.LineOf(text, found.End).End)
            {
                // A quote taking all to its line's end ends on that line's last character, inclusive.
                return (found.Start, new VimTarget(VimMotions.StepBack(text, found.End), VimMotionKind.Inclusive));
            }
            bool exclusive = command.Argument is "s" or "\"" or "'" or "`" || found.End <= found.Start;
            return exclusive ? (found.Start, new VimTarget(found.End, VimMotionKind.Exclusive))
                : (found.Start, new VimTarget(LastTaken(text, found.End), VimMotionKind.Inclusive));
        }
        (int caretFirst, int caretLast) = Shown(text.GetLineFromOffset(caret));
        if (op == "c" && command.Name is "w" or "W" && caretLast == caretFirst && caret < text.Length && VimMotions.KindAt(text, caret, bigWord: true) != 0
            && SpanOf(command with { Forced = null }, op, text, caret, view) is ({ } word, _, _) && word.End > word.Start)
        {
            return (word.Start, new VimTarget(LastTaken(text, word.End), VimMotionKind.Inclusive));
        }
        if (Target(command, text, caret, operating: true, view) is not { } target)
        {
            return null;
        }
        LineSpan ends = VimMotions.LineOf(text, target.Offset);
        if (command.Name == "]]" && target.Kind == VimMotionKind.Exclusive && target.Offset == caret && VimMotions.LineOf(text, caret) is var on
            && caret > on.Start && caret < on.End)
        {
            // ]] taking nothing past its line's start ends on the caret's character.
            return (caret, target with { Kind = VimMotionKind.Inclusive });
        }
        return command.Name is "l" or " " or "w" or "W" or "(" or ")" or "]]" or "][" && target.Kind == VimMotionKind.Exclusive && target.Offset > caret
            && ends.Length > 0 && target.Offset == ends.End
            ? (caret, new VimTarget(VimMotions.StepBack(text, target.Offset), VimMotionKind.Inclusive))
            : (caret, target);
    }

    /// <summary>The last place an inclusive end takes before <paramref name="end"/>: the character before it, or an empty
    /// line it opens, whose place an inclusive end takes.</summary>
    private static int LastTaken(TextSnapshot text, int end) =>
        VimMotions.LineOf(text, end) is { Length: 0 } empty && empty.Start == end && end > 0 ? end : VimMotions.StepBack(text, end);

    /// <summary>Where a yank of whole lines from the caret's own (yy, Y, y_) leaves the caret: where it is, but one line's goes
    /// back to the column j and k aim at where that comes before it, as it does once :&gt; moved the caret alone.</summary>
    private int YankedFrom(Command command, TextSnapshot text, int caret, IVimView view) =>
        command.Count <= 1 && operatorAim is { } aim and not int.MaxValue
            ? Math.Min(caret, Settled(text, VimMotions.OffsetAtColumn(text, text.GetLineFromOffset(caret), aim, view.Indent.TabWidth), breakEnds)) : caret;

    /// <summary>The text an operator's motion takes from <paramref name="caret"/> to <paramref name="target"/>, as <see
    /// cref="SpanOf"/> gives it.</summary>
    private (VimSpan Span, int Landing, bool Inclusive)? MotionSpan(Command command, string op, TextSnapshot text, int caret, IVimView view, VimTarget target)
    {
        (int caretFirst, int caretLast) = Shown(text.GetLineFromOffset(caret));
        if (target.Kind == VimMotionKind.Linewise)
        {
            // A closed fold at either end is taken whole, one beginning the lines leaving a yank at its first line's start.
            (int from, int foldEnd) = Shown(Math.Min(text.GetLineFromOffset(caret), text.GetLineFromOffset(target.Offset)));
            int to = Shown(Math.Max(text.GetLineFromOffset(caret), text.GetLineFromOffset(target.Offset))).Last;
            int landing = foldEnd > from ? text.GetLineStart(from) : command.Name == "_" && op == "y" ? YankedFrom(command, text, caret, view) : Math.Min(caret, target.Offset);
            return (new VimSpan(text.GetLineStart(from), text.GetLineStart(to), true), landing, false);
        }
        int start = Math.Min(caret, target.Offset);
        int stop = Math.Max(caret, target.Offset);
        (int stopFirst, int stopLast) = Shown(text.GetLineFromOffset(stop));
        // An exclusive end at a later line's start ends at the line before, whatever folds that line.
        bool foldEnds = target.Offset > caret && stopLast > stopFirst
            && !(target.Kind == VimMotionKind.Exclusive && stop == VimMotions.LineOf(text, stop).Start && text.GetLineFromOffset(stop) > text.GetLineFromOffset(caret));
        // l and Space from a line's last character, where an operator's goes no further, take that character alone.
        bool stuck = command.Name is "l" or " " && target.Offset == VimMotions.LineOf(text, caret).End && TextNavigation.NextGrapheme(text, caret) >= target.Offset;
        if (target.Offset > caret && !stuck)
        {
            // Forward, a closed fold the caret stands in, or the motion ends in, is taken whole to its last line's end.
            start = caretLast > caretFirst ? text.GetLineStart(caretFirst) : start;
            stop = foldEnds ? text.GetLine(stopLast).End : stop;
        }
        if (!foldEnds && target.Kind == VimMotionKind.Inclusive && stop < VimMotions.LineOf(text, stop).End)
        {
            stop = TextNavigation.NextGrapheme(text, stop);
        }
        int startLine = text.GetLineFromOffset(start);
        int stopLine = text.GetLineFromOffset(stop);
        if (target.Kind == VimMotionKind.Exclusive && stopLine > startLine && stop == text.GetLineStart(stopLine))
        {
            // An exclusive motion ending at a line's start ends at the line before; from the indent, it takes whole lines.
            reachedPast = stopLine;
            if (VimMotions.InIndent(text, start))
            {
                madeLinewise = true;
                return (new VimSpan(text.GetLineStart(startLine), text.GetLineStart(stopLine - 1), true), start, false);
            }
            stop = text.GetLine(stopLine - 1).End;
        }
        // ( and ) are exclusive, though stretched to take the text's last character, but forced characterwise they are inclusive.
        return (new VimSpan(start, stop, false), start, target.Kind == VimMotionKind.Inclusive && (command.Name is not ("(" or ")") || command.Forced == "v"));
    }
}
