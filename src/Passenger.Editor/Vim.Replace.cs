using System.Text;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Replace mode, typed over the text at every caret, and macros: keys recorded into a register by q and pressed
/// again by @.</summary>
public sealed partial class Vim
{
    /// <summary>The most keys one @ presses, its macros' own @s counted: a macro calling itself ends there.</summary>
    public const int MostReplayed = 100_000;

    /// <summary>What each caret of replace mode typed over, newest last: the text it replaced, empty where it went past
    /// the line's end or put an indent's blank, or for a line break "\n" and the blanks after the caret it took.</summary>
    private List<List<string>> replaced = [];

    /// <summary>For each caret of replace mode, the blanks the last line break put before it as the new line's indent,
    /// while nothing else was typed on that line, less those Backspace took back; 0 with none.</summary>
    private int[] autoIndents = [];

    /// <summary>For each caret of replace mode, whether Backspace took back a blank of the indent the last line break put
    /// (<see cref="autoIndents"/>), so Escape leaves a last blank of it.</summary>
    private bool[] indentsTakenBack = [];

    /// <summary>The replace session under way.</summary>
    private ReplaceSession? replacing;

    /// <summary>The keys recorded so far and the register they go to, while q records.</summary>
    private (char Register, List<string> Keys)? recording;

    /// <summary>The register @ last pressed, for @@.</summary>
    private char? lastPlayed;

    /// <summary>The register keys are being recorded into, for the status bar; null while nothing records.</summary>
    public char? Recording => recording?.Register;

    /// <summary>A replace session: the command that began it, its count and what it typed, and where its first caret began,
    /// for [ (<see cref="LeaveReplace"/>); <see cref="Moved"/> where a key that moved the carets began it
    /// (<see cref="FollowMoved"/>), what it types kept for . as an insert, as Vim keeps it.</summary>
    private sealed record ReplaceSession(Command Command, StringBuilder Typed, (int Line, int Column) Began)
    {
        public bool Moved { get; init; }
    }

    private VimResult EnterReplace(Command command, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        Mode = VimMode.Replace;
        OpenAtCarets(text, selections, view);
        BeginOver(command, text, selections, moved: false);
        return new VimResult(true, selections);
    }

    /// <summary>A replace session begun at the carets, nothing yet typed over.</summary>
    private void BeginOver(Command command, TextSnapshot text, SelectionSet selections, bool moved)
    {
        replaced = [.. selections.Items.Select(_ => new List<string>())];
        (autoIndents, indentsTakenBack) = (new int[selections.Count], new bool[selections.Count]);
        int first = selections.Items.Min(c => c.Caret);
        int line = text.GetLineFromOffset(first);
        replacing = new ReplaceSession(command, new StringBuilder(), (line, first - text.GetLineStart(line))) { Moved = moved };
        movedFrom = null;
    }

    /// <summary>What a replace session typed kept for . to type again and marked [ and ], as it ends at
    /// <paramref name="carets"/> in <paramref name="text"/> with no edit of its own; one a move began that typed nothing
    /// leaves both to the session before it.</summary>
    private void EndOver(ReplaceSession session, TextSnapshot text, SelectionSet carets)
    {
        string typed = session.Typed.ToString();
        if (session.Moved && typed.Length == 0)
        {
            return;
        }
        if (!replaying)
        {
            lastChange = new ChangeMade(session.Command.Keys, session.Command.Count, typed);
        }
        LandAt('[', session.Began.Line, session.Began.Column);
        LandAt(']', text, carets.Items.Min(c => c.Caret));
    }

    /// <summary>For each caret of replace mode, whether the indent the last line break put stands alone on its line, which
    /// goes as replace mode ends or the caret leaves the line, but a last blank Backspace left of it.</summary>
    private bool[] IndentsLeft() => [.. autoIndents.Select((blanks, i) => blanks > 1 || (blanks == 1 && !indentsTakenBack[i]))];

    /// <summary>A key in replace mode: a character typed over the one at each caret (or added at a line's end), Enter a
    /// line break added, the new line indented as Vim's autoindent indents it (<see cref="TypeOver"/>), Backspace putting
    /// back what the last key typed over, Escape back to normal mode.</summary>
    private VimResult PressReplace([IdentifierOf(typeof(VimKeys))] string key, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (key == VimKeys.Escape)
        {
            return LeaveReplace(text, selections, view);
        }
        if (key == VimKeys.CtrlO)
        {
            return OneCommand(text, selections, view);
        }
        if (replaced.Count != selections.Count)
        {
            replaced = [.. selections.Items.Select(_ => new List<string>())];
            (autoIndents, indentsTakenBack) = (new int[selections.Count], new bool[selections.Count]);
        }
        if (key == VimKeys.Backspace)
        {
            if (replacing is { } session && session.Typed.Length > 0)
            {
                session.Typed.Length -= Math.Max(1, char.IsLowSurrogate(session.Typed[^1]) ? 2 : 1);
            }
            return TakeBack(text, selections);
        }
        if (VimKeys.Typed(key, enterBreaks: true) is not { } typed)
        {
            return key == VimKeys.Delete ? VimResult.Held : VimResult.Left;
        }
        replacing?.Typed.Append(typed);
        return TypeOver(text, selections, typed, view);
    }

    private VimResult TypeOver(TextSnapshot text, SelectionSet selections, string typed, IVimView view)
    {
        List<TextEdit> edits = [];
        List<int> landings = [];
        for (int i = 0; i < selections.Count; i++)
        {
            int caret = selections.Items[i].Caret;
            LineSpan line = VimMotions.LineOf(text, caret);
            if (typed == "\n")
            {
                // The new line takes the indent before the caret, the blanks after it going; a bare indent the last break put goes too.
                int rest = caret;
                while (rest < line.End && text[rest] is ' ' or '\t')
                {
                    rest++;
                }
                bool bare = autoIndents[i] > 0 && caret - line.Start == autoIndents[i] && TextNavigation.IndentEnd(text, line) >= caret;
                string indent = text.GetText(line.Start, Math.Min(TextNavigation.IndentEnd(text, line), caret) - line.Start);
                int from = bare ? line.Start : caret;
                edits.Add(new TextEdit(from, rest - from, view.LineEnding + indent));
                replaced[i].Add("\n" + text.GetText(caret, rest - caret));
                replaced[i].AddRange(Enumerable.Repeat(string.Empty, indent.Length));
                landings.Add(view.LineEnding.Length + indent.Length);
                (autoIndents[i], indentsTakenBack[i]) = (indent.Length, false);
                continue;
            }
            (autoIndents[i], indentsTakenBack[i]) = (0, false);
            int end = caret < line.End ? TextNavigation.NextGrapheme(text, caret) : caret;
            replaced[i].Add(text.GetText(caret, end - caret));
            edits.Add(new TextEdit(caret, end - caret, typed));
            landings.Add(typed.Length);
        }
        EditPlan plan = Placed(text, edits, landings, selections.PrimaryIndex);
        // . where it typed; a break's at the line's end, or past it where nothing came after on an indented line.
        TextEdit first = plan.Edits[0];
        LineSpan on = VimMotions.LineOf(text, first.Start);
        bool broke = typed == "\n" && first.Start == on.End && Math.Min(TextNavigation.IndentEnd(text, on), first.Start) > on.Start;
        LandAt('.', text.Apply(plan.Edits), broke ? first.Start + first.Text.Length : first.Start);
        return new VimResult(true, Edits: [plan]);
    }

    /// <summary>Backspace in replace mode: what the last character typed over put back at each caret, the caret before it;
    /// a caret with nothing typed steps back alone.</summary>
    private VimResult TakeBack(TextSnapshot text, SelectionSet selections)
    {
        List<TextEdit> edits = [];
        List<int> landings = [];
        List<Selection> moved = [];
        for (int i = 0; i < selections.Count; i++)
        {
            int caret = selections.Items[i].Caret;
            List<string> stack = replaced[i];
            if (stack.Count == 0)
            {
                // With nothing typed over, Backspace goes back alone, from a line's start to the end of the line before, where [ goes too.
                LineSpan on = VimMotions.LineOf(text, caret);
                bool up = caret == on.Start && on.Line > 0;
                moved.Add(Selection.At(up ? text.GetLine(on.Line - 1).End : Math.Max(VimMotions.StepBack(text, caret), on.Start)));
                if (up && replacing is { } session && session.Began.Line >= on.Line)
                {
                    replacing = session with { Began = (on.Line - 1, text.GetLine(on.Line - 1).Length) };
                }
                continue;
            }
            string was = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            // A blank of the indent the last line break put, nothing typed after it, taken back leaves the rest of it that indent.
            bool indentBlank = autoIndents[i] > 0 && was.Length == 0;
            (autoIndents[i], indentsTakenBack[i]) = (indentBlank ? autoIndents[i] - 1 : 0, indentBlank);
            int back = VimMotions.StepBack(text, caret);
            if (was.StartsWith('\n'))
            {
                // A line break taken back puts back the blanks it took after the caret.
                LineSpan before = text.GetLine(Math.Max(0, text.GetLineFromOffset(caret) - 1));
                edits.Add(new TextEdit(before.End, caret - before.End, was[1..]));
                landings.Add(0);
                continue;
            }
            edits.Add(new TextEdit(back, caret - back, was));
            landings.Add(0);
        }
        if (edits.Count == 0)
        {
            return new VimResult(true, SelectionSet.Create(moved, Math.Min(selections.PrimaryIndex, moved.Count - 1)));
        }
        EditPlan plan = Placed(text, edits, landings, selections.PrimaryIndex);
        TextEdit first = plan.Edits[0];
        if (first.Text.Length > 0 || text.GetText(first.Start, first.Length).IndexOf('\n', StringComparison.Ordinal) < 0)
        {
            // . where a character was put back or taken; where a line break alone was taken, at the caret's place before, the line after it.
            LandAt('.', text.Apply(plan.Edits), first.Start);
        }
        else
        {
            int line = text.GetLineFromOffset(first.End);
            LandAt('.', line, first.End - text.GetLineStart(line));
        }
        return new VimResult(true, Edits: [plan]);
    }

    /// <summary>Edits made one step of the session's undo, each caret <paramref name="landings"/> past its edit's start.</summary>
    private static EditPlan Placed(TextSnapshot text, List<TextEdit> edits, List<int> landings, int primary)
    {
        List<(TextEdit Edit, int Landing)> sorted = [.. edits.Zip(landings).OrderBy(e => e.First.Start)];
        List<TextEdit> apart = [];
        List<int> carets = [];
        int shift = 0;
        foreach ((TextEdit edit, int landing) in sorted)
        {
            if (apart.Count > 0 && apart[^1].End > edit.Start)
            {
                continue;
            }
            apart.Add(edit);
            carets.Add(edit.Start + shift + landing);
            shift += edit.Text.Length - edit.Length;
        }
        return new EditPlan(apart, SelectionSet.Create([.. carets.Select(Selection.At)], Math.Min(primary, carets.Count - 1)), EditKind.Joined);
    }

    /// <summary>Escape in replace mode: a count types what was typed over again, the carets step back onto the text, and
    /// what was typed is kept for . to type over again.</summary>
    private VimResult LeaveReplace(TextSnapshot text, SelectionSet selections, IVimView view, bool stepBack = true)
    {
        Mode = VimMode.Normal;
        ReplaceSession? session = replacing;
        replacing = null;
        movedFrom = null;
        List<EditPlan> plans = [];
        string typed = session?.Typed.ToString() ?? string.Empty;
        // One a move began that typed nothing leaves . and the marks [ and ] to the session before it.
        bool keeps = session is not { Moved: true } || typed.Length > 0;
        if (session is { } s && s.Command.Count > 1 && typed.Length > 0)
        {
            int times = Math.Min(s.Command.Count - 1, MostRepeatedText / typed.Length);
            for (int i = 0; i < times; i++)
            {
                foreach (char c in typed)
                {
                    EditPlan plan = TypeOver(text, selections, c.ToString(), view).Edit!;
                    plans.Add(plan);
                    (text, selections) = (text.Apply(plan.Edits), plan.Selections);
                }
            }
        }
        if (session is { } begun && !replaying && keeps)
        {
            lastChange = new ChangeMade(begun.Command.Keys, begun.Command.Count, typed);
        }
        // An indent a line break put, with nothing typed after it, goes as Escape leaves replace mode, but a last blank Backspace left of it.
        bool[] going = IndentsLeft();
        if (going.Any(goes => goes)
            && Unindented(text, SelectionSet.Create([.. selections.Items.Where((_, i) => i < going.Length && going[i])], 0)) is { } unindented)
        {
            plans.Add(unindented);
            (text, selections) = (text.Apply(unindented.Edits), TextEditing.MapThrough(selections, unindented.Edits));
        }
        Stopped(text, selections);
        if (session is { } ended && keeps)
        {
            // [ where the session began, ] where it stopped.
            LandAt('[', ended.Began.Line, ended.Began.Column);
            LandAt(']', text, selections.Items.Min(c => c.Caret));
        }
        SelectionSet back = selections.With(c => Selection.At(Settled(text, stepBack ? Math.Max(VimMotions.StepBack(text, c.Caret), VimMotions.LineOf(text, c.Caret).Start) : c.Caret, breakEnds)));
        if (plans.Count == 0)
        {
            return new VimResult(true, back);
        }
        plans[^1] = plans[^1] with { Selections = back };
        return new VimResult(true, Edits: plans);
    }

    /// <summary>q with a register begins recording keys into it, q again ends it; @ with a register presses its keys
    /// again (count times), @@ the register pressed last.</summary>
    private VimResult Macro(Command command)
    {
        if (command.Name == "q")
        {
            char name = command.Argument![0];
            recording = (name, []);
            return VimResult.Held;
        }
        char? register = command.Argument == "@" ? lastPlayed : command.Argument![0];
        if (register is not { } played || Registers.Get(played) is not { } macro)
        {
            return VimResult.Held;
        }
        lastPlayed = played;
        List<string> keys = VimKeys.Pressed(macro.Text);
        int times = Math.Clamp(command.Count, 1, Math.Max(1, MostReplayed / Math.Max(1, keys.Count)));
        List<string> replay = [.. Enumerable.Repeat(keys, times).SelectMany(k => k)];
        return new VimResult(true) { Replay = replay, Played = replay.Count };
    }

    /// <summary>The key just pressed recorded, while q records; the q ending it ends the recording instead, keeping
    /// what was recorded in its register.</summary>
    private bool Recorded([IdentifierOf(typeof(VimKeys))] string key)
    {
        if (recording is not { } r)
        {
            return false;
        }
        if (key == "q" && Mode == VimMode.Normal && pending.Count == 0 && commandLine is null)
        {
            Registers.Record(r.Register, VimKeys.Recorded(r.Keys));
            recording = null;
            return true;
        }
        if (VimKeys.Recordable(key))
        {
            r.Keys.Add(key);
        }
        return false;
    }
}
