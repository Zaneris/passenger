using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

public enum VimMode
{
    Normal,
    Insert,
    Visual,
    VisualLine,
    VisualBlock,
    Replace,
}

/// <summary>What a key did in Vim mode: taken, or left to the keymap; and what the editor is to do with it: carets to set,
/// edits to apply in turn as one step of undo, or one of <see cref="EditorActions"/> to run <see cref="Repeat"/> times.</summary>
public sealed record VimResult(bool Taken, SelectionSet? Selections = null, IReadOnlyList<EditPlan>? Edits = null, string? Action = null, int Repeat = 1)
{
    public static readonly VimResult Left = new(false);

    public static readonly VimResult Held = new(true);

    /// <summary>Text a yank or delete wrote to + or *, for the editor to put on the system clipboard.</summary>
    public VimRegister? ToClipboard { get; init; }

    /// <summary>A put from + or *: the editor reads the system clipboard and hands it to <see cref="Vim.PutClipboard"/>.</summary>
    public bool ReadsClipboard { get; init; }

    /// <summary>Keys for the editor to press in turn, as typed (a macro's): insert mode's typing its own to do.</summary>
    public IReadOnlyList<string>? Replay { get; init; }

    /// <summary>How many of <see cref="Replay"/>'s first keys are played (a macro's, :normal's, a mapping's), whose changes
    /// are one step of undo, as Vim's undo takes them, an insert session they leave open joining it; the rest, typed ahead
    /// of a mapping, are each their own.</summary>
    public int Played { get; init; }

    /// <summary>A search's matches for the editor to show by its own find; an empty query to show none (:noh); null to
    /// leave what is shown.</summary>
    public SearchQuery? Highlight { get; init; }

    /// <summary>Words for the host's status bar: a search's wrap or failure, an ex command's answer or refusal.</summary>
    public Words? Message { get; init; }

    public bool MessageIsError { get; init; }

    /// <summary>What only the host can do: save, close or open a file, or step through its places.</summary>
    public VimRequest? Request { get; init; }

    /// <summary>Where the caret jumped from, for the host's places (Back and Forward).</summary>
    public int? JumpedFrom { get; init; }

    /// <summary>A change Vim's undo takes a step for whatever it changed: where <see cref="Edits"/> change no text, the
    /// host takes a step of nothing (<see cref="TextDocument.Unchanged"/>), so the next undo takes that back.</summary>
    public bool TakesStep { get; init; }

    /// <summary>Whether the first of <see cref="Edits"/> belongs to the step of undo the text's last change went into, though
    /// the host broke its undo since (a move did): an indent an insert left alone on a line taken back as the move ends the
    /// insert, as Vim's autoindent takes it; the rest a step of their own.</summary>
    public bool Amends { get; init; }

    /// <summary>Whether insert or replace mode resumes after the command CTRL-O ran: <see cref="Edits"/> the command's own
    /// step of undo, the session's a step after them.</summary>
    public bool ResumesInsert { get; init; }

    /// <summary>Whether the caret is to be brought into sight anew where it stands, as many rows and columns round it as the
    /// options now keep.</summary>
    public bool Reveals { get; init; }

    /// <summary>The last of <see cref="Edits"/>, or null with none.</summary>
    public EditPlan? Edit => Edits is { Count: > 0 } edits ? edits[^1] : null;

    /// <summary>Whether <see cref="Edits"/> change no text: none given, or each an edit of nothing.</summary>
    public bool ChangesNothing => Edits is null || Edits.All(plan => plan.Edits.All(edit => edit.Length == 0 && edit.Text.Length == 0));
}

/// <summary>Vim's normal and insert modes as a function from keys to what the editor does, knowing nothing of the window.
/// Keys come in Vim's notation ("w", "G", "&lt;Esc&gt;", "&lt;C-r&gt;"); counts, registers, operators with motions and text
/// objects, puts and . act at every caret alike; a key normal mode doesn't take (a shortcut with Cmd, an arrow) is left to
/// the keymap, so the IDE's own keys keep working.</summary>
public sealed partial class Vim(VimRegisters registers)
{
    /// <summary>The keys with Ctrl Vim mode takes, in normal, visual or insert mode, and what each does there, which
    /// Settings may give to the keymap instead.</summary>
    public static readonly IReadOnlyList<(string Key, Words Does)> CtrlKeys =
        [(VimKeys.CtrlR, VimWords.CtrlRDoes), (VimKeys.CtrlV, VimWords.CtrlVDoes), (VimKeys.CtrlO, VimWords.CtrlODoes), (VimKeys.CtrlI, VimWords.CtrlIDoes),
            (VimKeys.CtrlD, VimWords.CtrlDDoes), (VimKeys.CtrlU, VimWords.CtrlUDoes), (VimKeys.CtrlE, VimWords.CtrlEDoes), (VimKeys.CtrlY, VimWords.CtrlYDoes),
            (VimKeys.CtrlF, VimWords.CtrlFDoes), (VimKeys.CtrlB, VimWords.CtrlBDoes), (VimKeys.CtrlA, VimWords.CtrlADoes), (VimKeys.CtrlX, VimWords.CtrlXDoes),
            (VimKeys.CtrlL, VimWords.CtrlLDoes), (VimKeys.CtrlW, VimWords.CtrlWDoes), (VimKeys.CtrlC, VimWords.CtrlCDoes), (VimKeys.CtrlT, VimWords.CtrlTDoes),
            (VimKeys.CtrlN, VimWords.CtrlNDoes), (VimKeys.CtrlP, VimWords.CtrlPDoes)];

    /// <summary>The most undos or redos a count asks for at once: the window queues each apart.</summary>
    private const int MostRepeated = 1000;

    /// <summary>The most characters a count's repeats of a put or an insert make at once.</summary>
    private const int MostRepeatedText = 10_000_000;

    private static readonly IVimView PlainView = new VimTextView(new IndentOptions());

    private readonly List<string> pending = [];

    /// <summary>The display columns j and k aim for, one per caret of <see cref="wantedFor"/>, so a short line passed
    /// over doesn't pull the caret left for good.</summary>
    private int[] wanted = [];

    private SelectionSet? wantedFor;

    /// <summary>Vim's 'scroll': the lines CTRL-D and CTRL-U scroll, set by a count given either; null for half the rows shown.</summary>
    private int? scrollLines;

    /// <summary>The last f, F, t or T, for ; and , to repeat.</summary>
    private (string Target, bool Back, bool Till)? lastFind;

    /// <summary>The last change, for . to make again.</summary>
    private ChangeMade? lastChange;

    /// <summary>The insert session under way.</summary>
    private InsertSession? inserting;

    /// <summary>An arrow, Home, End or a Page key insert or replace mode left to the keymap, or a click, till the next key
    /// (<see cref="FollowMoved"/>).</summary>
    private MovedFrom? movedFrom;

    /// <summary>A put from + or * waiting for the clipboard's text.</summary>
    private (bool Before, int Count, bool CursorAfter)? clipboardPut;

    /// <summary>Set while . makes the last change again, which records nothing.</summary>
    private bool replaying;

    /// <summary>Set while . makes the last change again with a count of its own.</summary>
    private bool replayingCounted;

    /// <summary>Whether the file keeps a final line break (<see cref="IVimView.KeepsFinalLineBreak"/>), as the view said
    /// for what is being done: where it keeps none, a final line break begins an empty last line.</summary>
    private bool breakEnds = true;

    /// <summary>The lines closed folds hide (<see cref="IVimView.Folded"/>), as the view said for what is being done: a
    /// line showing a fold and the lines it hides are one line to j and k, to operators over lines and to visual mode.</summary>
    private IReadOnlyList<(int First, int Last)> folded = [];

    /// <summary>Where the operator's object or motion that just failed left its caret, a count cut short; null where it stays.</summary>
    private int? ranOutAt;

    /// <summary>Set where an operator acted, whatever it changed (x on an empty line, gU over capitals), which is a change
    /// made, not one that failed.</summary>
    private bool actedOnNothing;

    /// <summary>The line an exclusive motion just ended at the start of, which the operator's stretch leaves out; null with none.</summary>
    private int? reachedPast;

    /// <summary>Set where the span an operator takes became whole lines from characters (an exclusive motion from the
    /// indent, an inner block over lines), whose delete or shift leaves the caret on the first non-blank, as Vim's.</summary>
    private bool madeLinewise;

    /// <summary>Set where an operator's ` went to a mark not set, so the next command, a delete or change however small,
    /// goes to register 1 as one over a ` does; the next command or command line takes it (<see cref="jumpCarried"/>).</summary>
    private bool jumpOwed;

    /// <summary>Whether the command under way took <see cref="jumpOwed"/>, for the length of that command alone.</summary>
    private bool jumpCarried;

    /// <summary>Set while a command writes into a text a delete emptied (<see cref="OnOneEmptyLine"/>), whose one empty line
    /// a delete or change takes nothing of, as Vim's empty buffer gives its registers nothing.</summary>
    private bool intoEmptied;

    /// <summary>Whether the insert session under way began on an emptied text's one line, which it leaves emptied where it
    /// types nothing.</summary>
    private bool typingIntoEmptied;

    /// <summary>The marks the last command sets, each at its line and column in the text its edits make, which the next key
    /// sets once those edits are the text's (<see cref="Land"/>): ^ where insert or replace mode stopped, and [ ] and . about
    /// what a change or yank took (<see cref="TakenMarks"/>, <see cref="TypedMarks"/>).</summary>
    private readonly List<(char Name, int Line, int Column)> landing = [];

    /// <summary>Whether a delete took the mark ' away with its line since it was last set, so '' and `` go nowhere.</summary>
    private bool jumpMarkGone;

    /// <summary>The column of the ' an operator over a jump set, from then till its edits are the text's, the next key
    /// landing it (<see cref="LandJump"/>); null with none.</summary>
    private int? jumpLanding;

    /// <summary>The lines Vim's undo keeps for the change of each step of a host's undo Vim mode made, where its edits
    /// alone would say otherwise (a put, an o or O), by the step (<see cref="IVimView.UndoStep"/>).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, UndoLines> StepLines = new();

    /// <summary>The lines Vim's undo keeps for the last command's change, kept by its step at the next key
    /// (<see cref="KeepUndoLines"/>); null where its edits say them.</summary>
    private UndoLines? undoLines;

    /// <summary>The step of the host's undo the text's last change went into as the command under way began, so the next
    /// key knows whether its change made a step of its own.</summary>
    private object? stepBefore;

    /// <summary>Where Vim's undo and redo leave the cursor for each step of the host's undo Vim mode made, by the step
    /// (<see cref="UndoneCaret"/>).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, UndoCursor> StepCursors = new();

    /// <summary>Where the undo and redo of the change under way leave the cursor, kept by its step once it made one
    /// (<see cref="KeepUndoLines"/>): what the command says, else where it landed [; null till either.</summary>
    private UndoCursor? undoCursor;

    /// <summary>The caret's line and column as the command under way began, in the text before it; null where it began
    /// from several carets, whose undo puts back the host's own.</summary>
    private UndoCursor? commandCaret;

    /// <summary>Set where the command under way ran as a change, which Vim's undo takes a step for whatever it changed
    /// (<see cref="VimResult.TakesStep"/>): an operator but a yank over what its motion took, a ~, r or J done, a shift
    /// of lines; a motion that fails, or an insert that types nothing, takes none.</summary>
    private bool stepTaken;

    /// <summary>Set where = asked the host to lay lines out, till a change the host made comes (<see cref="LaidOut"/>).</summary>
    private bool layoutAsked;

    /// <summary>The lines each = asked laid out, which Vim's undo keeps whatever the layout changed, by the request: kept by
    /// the step the layout makes once the host says which (<see cref="LaidOut(VimRequest, object?)"/>), whatever keys came
    /// before it.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<VimRequest, UndoLines> LayoutLines = new();

    /// <summary>Where the undo and redo of the layout each = asked for leave the cursor, by the request, kept by the step the
    /// layout makes as <see cref="LayoutLines"/> are.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<VimRequest, UndoCursor> LayoutCursors = new();

    public Vim()
        : this(new VimRegisters())
    {
    }

    public VimMode Mode { get; private set; } = VimMode.Normal;

    /// <summary>The count and keys typed toward a command not yet complete ("2d"), and toward a mapping, for the status bar.</summary>
    public string Pending => string.Concat(pending) + string.Concat(typedAhead);

    /// <summary>Whether the keys typed so far in normal or visual mode wait for a character (<see cref="WaitsForCharacter"/>),
    /// which a dead key or an input method may give as text alone.</summary>
    public bool AwaitsCharacter => Mode is not (VimMode.Insert or VimMode.Replace) && commandLine is null && typedAhead.Count == 0 && WaitsForCharacter;

    /// <summary>Whether normal mode's keys typed so far hold an operator waiting for its motion or object (d, c, y, &lt;,
    /// &gt;, =, g~, gu, gU, gq, gw), a register's name passed over.</summary>
    public bool AwaitsMotion
    {
        get
        {
            if (Mode != VimMode.Normal || commandLine is not null)
            {
                return false;
            }
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i] == "\"")
                {
                    i++;
                    continue;
                }
                if (pending[i] is "d" or "c" or "y" or ">" or "<" or "=" || (pending[i] == "g" && i + 1 < pending.Count && pending[i + 1] is "~" or "u" or "U" or "q" or "w"))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Whether the keys typed so far end with a command waiting for a character of its own (f, t, r, m, a mark, q,
    /// @, the register " names), not with a register's name.</summary>
    private bool WaitsForCharacter => pending.Count > 0 && !(pending.Count >= 2 && pending[^2] == "\"")
        && pending[^1] is "f" or "F" or "t" or "T" or "r" or "m" or "'" or "`" or "q" or "@" or "\"";

    /// <summary>The registers yanks, deletes and puts use: the set the editor's host gives, shared by the editors it
    /// holds, and a set of the Vim's own where none is given.</summary>
    public VimRegisters Registers { get; set; } = registers;

    /// <summary>Set while the host presses a macro's or :normal's keys, which q records none of.</summary>
    public bool Playing { get; set; }

    public VimResult Press([IdentifierOf(typeof(VimKeys))] string key, TextSnapshot text, SelectionSet selections, IVimView? view = null) =>
        Stepped(AfterOneCommand(key, PressKey(key, text, selections, view), text, selections));

    /// <summary>Insert mode's CTRL-O: 1 as the key that pressed it is done, 2 while its one command is under way, 0 else.</summary>
    private int oneCommand;

    /// <summary>Whether CTRL-O was pressed in replace mode, which its one command resumes.</summary>
    private bool oneCommandOver;

    /// <summary>How many keys a macro or mapping CTRL-O's command pressed has still to press, after which insert mode resumes.</summary>
    private int replayAhead;

    /// <summary>Whether the insert CTRL-O's command resumed begins at the next key, once the host has done its action.</summary>
    private bool resumesAtNextKey;

    /// <summary>Whether CTRL-O was pressed with the caret past its line's end, where insert mode resumes past the line's last
    /// character if the command leaves the caret on it.</summary>
    private bool oneCommandAtEnd;

    /// <summary>Insert or replace mode resumed where CTRL-O's one command is done: normal mode with nothing typed toward
    /// another, a macro's or mapping's keys all pressed, the command's own insert (a, o) not nesting, Escape cancelling it;
    /// the resumed session one a move began, so typing nothing leaves . to the one before.</summary>
    private VimResult AfterOneCommand([IdentifierOf(typeof(VimKeys))] string key, VimResult result, TextSnapshot text, SelectionSet selections)
    {
        if (oneCommand == 1 || replaying)
        {
            oneCommand = oneCommand == 1 ? 2 : oneCommand;
            return result;
        }
        int pressed = result.Replay is { } more ? result.Played > 0 ? result.Played : more.Count : 0;
        if (oneCommand == 2 && (replayAhead > 0 || pressed > 0))
        {
            // A macro or mapping is one command: its keys, those it presses in turn too, are pressed before the session resumes.
            replayAhead = Math.Max(0, replayAhead - (replayAhead > 0 ? 1 : 0)) + pressed;
            if (replayAhead > 0)
            {
                return result;
            }
        }
        if (oneCommand == 0 || Mode != VimMode.Normal || pending.Count > 0 || commandLine is not null || typedAhead.Count > 0)
        {
            oneCommand = Mode is VimMode.Insert or VimMode.Replace ? 0 : oneCommand;
            replayAhead = oneCommand == 0 ? 0 : replayAhead;
            return result;
        }
        oneCommand = 0;
        Mode = oneCommandOver ? VimMode.Replace : VimMode.Insert;
        result = key == VimKeys.Escape ? result with { Taken = true } : result;
        if (result.Action is not null)
        {
            // What the host does (an undo) changes the text after this, so the insert resumed begins at the next key.
            resumesAtNextKey = true;
            return result with { ResumesInsert = true };
        }
        TextSnapshot after = text;
        SelectionSet carets = result.Selections ?? selections;
        foreach (EditPlan plan in result.Edits ?? [])
        {
            after = after.Apply(plan.Edits);
            carets = plan.Selections;
        }
        if (oneCommandAtEnd)
        {
            carets = carets.With(c => VimMotions.LineOf(after, c.Caret) is { Length: > 0 } line && c.Caret == VimMotions.StepBack(after, line.End) ? Selection.At(line.End) : c);
        }
        Resume(after, carets);
        return result.Edits is { Count: > 0 } edits
            ? result with { ResumesInsert = true, Edits = [.. edits.Take(edits.Count - 1), edits[^1] with { Selections = carets }] }
            : result with { ResumesInsert = true, Selections = carets };
    }

    /// <summary>Insert and replace mode's CTRL-O: the session ends as Escape ends it, its count dropped and the caret kept
    /// where it is (on the line's last character where it stood past it), and normal mode runs one command before it resumes.</summary>
    private VimResult OneCommand(TextSnapshot text, SelectionSet selections, IVimView view)
    {
        LineSpan line = VimMotions.LineOf(text, selections.Primary.Caret);
        oneCommandAtEnd = line.Length > 0 && selections.Primary.Caret == line.End;
        oneCommandOver = Mode == VimMode.Replace;
        if (inserting is { } session)
        {
            inserting = session with { Count = 0 };
        }
        if (replacing is { } over)
        {
            replacing = over with { Command = over.Command with { Count = 0 } };
        }
        VimResult left = oneCommandOver ? LeaveReplace(text, selections, view, stepBack: false) : LeaveInsert(text, selections, view, stepBack: false);
        (oneCommand, replayAhead) = (1, 0);
        return left;
    }

    /// <summary>The insert or replace session CTRL-O's command resumes, begun at the carets as a move begins one.</summary>
    private void Resume(TextSnapshot text, SelectionSet carets)
    {
        Command again = new(["i"], 0, null, null, "i", null);
        if (Mode == VimMode.Replace)
        {
            BeginOver(again, text, carets, moved: true);
            return;
        }
        Begin(again, "i", carets, text.Length, moved: true);
    }

    /// <summary>A result marked as a step of undo where the command it ends ran as a change (<see cref="stepTaken"/>);
    /// while . presses a change's keys, the mark waits for the result it makes.</summary>
    private VimResult Stepped(VimResult result)
    {
        if (replaying || !stepTaken)
        {
            return result;
        }
        stepTaken = false;
        return result with { TakesStep = true };
    }

    private VimResult PressKey(string key, TextSnapshot text, SelectionSet selections, IVimView? view)
    {
        view ??= PlainView;
        breakEnds = view.KeepsFinalLineBreak;
        folded = view.Folded(text);
        Land(text, selections, view);
        if (view.TakeBackspaced() is { Count: > 0 } backspaced && Mode == VimMode.Insert)
        {
            FollowBackspace(backspaced);
        }
        if (!replaying && !Playing && Recorded(key))
        {
            return VimResult.Held;
        }
        bool unmapped = unmappedLeft > 0;
        if (unmapped)
        {
            unmappedLeft--;
        }
        if (!replaying && !unmapped && !key.StartsWith(VimKeys.Go, StringComparison.Ordinal) && Mapped(key) is { } mapped)
        {
            return mapped;
        }
        // Shift+Tab is Tab but to a mapping, as Vim's insert mode takes it.
        key = key == VimKeys.ShiftTab ? VimKeys.Tab : key;
        if (commandLine is not null)
        {
            return PressCommandLine(key, text, selections, view);
        }
        if (key.StartsWith(VimKeys.Go, StringComparison.Ordinal) && int.TryParse(key.AsSpan(VimKeys.Go.Length), System.Globalization.CultureInfo.InvariantCulture, out int goLine))
        {
            Mode = VimMode.Normal;
            pending.Clear();
            // The line's start, j and k aiming on at the column they aimed at before.
            int aim = wantedFor is { } known && known.SameAs(selections) && wanted.Length > selections.PrimaryIndex ? wanted[selections.PrimaryIndex]
                : AimFrom(text, selections.Primary.Caret, view.Indent.TabWidth);
            return Aimed(SelectionSet.Single(text.GetLineStart(Math.Clamp(VimMotions.LastLine(text, breakEnds) - goLine, 0, VimMotions.LastLine(text, breakEnds)))), [aim]);
        }
        return Take(key, text, selections, view);
    }

    /// <summary>A key in any mode but the command line's.</summary>
    private VimResult Take([IdentifierOf(typeof(VimKeys))] string key, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (Mode is VimMode.Insert or VimMode.Replace)
        {
            if (resumesAtNextKey)
            {
                resumesAtNextKey = false;
                Resume(text, selections);
            }
            OpenAtCarets(text, selections, view);
            if (FollowMoved(text, selections, view) is not { } leftBlank)
            {
                return Typing(key, text, selections, view, made: false);
            }
            // The indent left on a line a caret moved off goes first, in the step before, as Vim's autoindent takes it back.
            VimResult then = Typing(key, text.Apply(leftBlank.Edits), leftBlank.Selections, view, made: true);
            return then.Edits is { Count: > 0 } edits ? then with { Edits = [leftBlank, .. edits], Amends = true }
                : then with { Edits = [then.Selections is { } at ? leftBlank with { Selections = at } : leftBlank], Selections = null, Amends = true };
        }
        if (IsVisual(Mode))
        {
            return PressVisual(key, text, selections, view);
        }
        if (key == VimKeys.Escape)
        {
            bool waiting = pending.Count > 0;
            pending.Clear();
            return waiting ? VimResult.Held : VimResult.Left;
        }
        if (key == VimKeys.CtrlR)
        {
            int redo = CountOnly();
            pending.Clear();
            return view.Refuses is { } why ? Refused(why) : new VimResult(true, Action: EditorActions.Redo, Repeat: Math.Clamp(redo, 1, MostRepeated));
        }
        if (key == VimKeys.Delete && pending.Count > 0)
        {
            // Delete after a count takes back the count's last digit, as Vim does.
            bool counting = pending.All(k => k.Length == 1 && char.IsAsciiDigit(k[0]));
            if (counting)
            {
                pending.RemoveAt(pending.Count - 1);
            }
            else
            {
                pending.Clear();
            }
            return VimResult.Held;
        }
        if (!IsVimKey(key))
        {
            pending.Clear();
            return VimResult.Left;
        }
        if (key is ":" or "/" or "?" && TakesCommandLine(pending, search: key != ":"))
        {
            jumpOwed = false;
            return OpenCommandLine(key[0], string.Empty);
        }
        pending.Add(key == VimKeys.Delete ? "x" : key);
        Command? command = Parse(pending, out bool incomplete);
        if (incomplete)
        {
            return VimResult.Held;
        }
        pending.Clear();
        searchSaid = null;
        stepBefore = view.UndoStep;
        BeginChange(text, selections);
        // A command Vim mode doesn't know is swallowed whole, so its keys never type into the text.
        SelectionSet? aimedFor = wantedFor;
        (jumpCarried, jumpOwed) = (jumpOwed, false);
        VimResult result;
        try
        {
            result = command is null ? VimResult.Held
                : WritesIntoEmpty(command, text, view) ? OnOneEmptyLine(command, text, view)
                : Run(command, text, selections, view);
        }
        finally
        {
            jumpCarried = false;
        }
        if ((command is { Operator: null, Name: "." or "p" or "P" or "gp" or "gP" or "~" or "r" or "h" or "l" or " " or VimKeys.Backspace or "f" or "F" or "t" or "T" or ";" or "," or "*" or "#"
                or "S" or "Y" or "s" or "x" or "X" or "J" or "gJ" or "%" or "+" or "-" or "_" or "[(" or "])" or "[{" or "]}" or VimKeys.CtrlA or VimKeys.CtrlX }
            && (ReferenceEquals(result, VimResult.Held) || result is { Edits: null, Selections: null, ReadsClipboard: false }))
            || (command is { Operator: not null, Name: not ("i" or "a" or "$" or "(" or ")" or "{" or "}" or "[[" or "]]" or "[]" or "][" or "b" or "B" or "ge" or "gE" or "n" or "N") }
                && ReferenceEquals(result, VimResult.Held)))
        {
            // One that can't act (nothing to repeat or put, no number, nowhere to go, its operator's motion failing but by sentence, paragraph, section, word back or search) keeps j and k's column.
            wantedFor = aimedFor;
        }
        if (command is { Operator: not null, Name: "$" } or { Operator: null, Name: "C" or "D" } && ReferenceEquals(result, VimResult.Held))
        {
            // An operator's $ cut short aims j and k at the line's end all the same.
            (wantedFor, wanted) = (selections, [.. Enumerable.Repeat(int.MaxValue, selections.Count)]);
        }
        return Told(result, command?.Name);
    }

    /// <summary>Whether a command writes into a text left empty in a file that keeps its final line break: a change, an
    /// insert or a put, which there writes into the one empty line Vim's empty buffer holds.</summary>
    private bool WritesIntoEmpty(Command command, TextSnapshot text, IVimView view) =>
        text.Length == 0 && breakEnds && view.Refuses is null && (command.Operator == "c"
            || command is { Operator: null, Name: "C" or "s" or "S" or "i" or "a" or "I" or "gI" or "gi" or "A" or "o" or "O" or "p" or "P" or "gp" or "gP" or "R" });

    /// <summary>A command that writes into an empty text run on the one empty line Vim's empty buffer holds, given its line
    /// break first, so what it writes keeps the file's final line break as Vim's 'eol' does; one that writes nothing (a put
    /// of an empty register) leaves the text empty.</summary>
    private VimResult OnOneEmptyLine(Command command, TextSnapshot text, IVimView view) =>
        OnOneEmptyLine((lined, carets) => Run(command, lined, carets, view), text, view);

    /// <summary>What <paramref name="act"/> does on the one empty line an emptied text holds, given its line break first,
    /// as <see cref="OnOneEmptyLine(Command, TextSnapshot, IVimView)"/> runs a command there.</summary>
    private VimResult OnOneEmptyLine(Func<TextSnapshot, SelectionSet, VimResult> act, TextSnapshot text, IVimView view)
    {
        EditPlan line = new([new TextEdit(0, 0, view.LineEnding)], SelectionSet.Single(0), EditKind.Joined);
        intoEmptied = true;
        VimResult result;
        try
        {
            result = act(text.Apply(line.Edits), line.Selections);
        }
        finally
        {
            intoEmptied = false;
        }
        typingIntoEmptied = Mode == VimMode.Insert;
        if (result.Edits is { Count: > 0 } made && made.Any(plan => !plan.Edits.Any() || plan.Edits.Any(edit => edit.Length > 0 || edit.Text.Length > 0)))
        {
            return result with { Edits = [line, .. made.Select(p => p with { Kind = EditKind.Joined })] };
        }
        if (result.Edits is { Count: > 0 } && Mode is not (VimMode.Insert or VimMode.Replace))
        {
            // Edits that each write nothing (a visual put of an empty register) leave the text empty, as Vim's buffer stays.
            return result with { Edits = null, Selections = SelectionSet.Single(0) };
        }
        return Mode is VimMode.Insert or VimMode.Replace ? result with { Edits = [line with { Selections = result.Selections ?? line.Selections }] } : result;
    }

    /// <summary>A result with what a search asks shown: its matches, and its wrap or failure in words.</summary>
    private VimResult Told(VimResult result, string? name)
    {
        if (name is "n" or "N" or "*" or "#" or "g*" or "g#" && result.Taken)
        {
            result = result with { Highlight = SearchShown() };
        }
        return searchSaid is { } said && result.Message is null ? result with { Message = said.Text, MessageIsError = said.Error } : result;
    }

    /// <summary>A change the text refuses (a file shown read-only), as Vim refuses a change where the buffer may not be
    /// changed: nothing changed, kept for . or written to a register, its words said, and the carets where given (at the
    /// start of what an operator took, as Vim leaves them).</summary>
    private static VimResult Refused(Words why, SelectionSet? carets = null) => new(true, carets) { Message = why.IsEmpty ? null : why, MessageIsError = true };

    /// <summary>The put a p or P from + or * asked for, with the clipboard's text the editor read.</summary>
    public VimResult PutClipboard(string clipboard, TextSnapshot text, SelectionSet selections, IVimView? view = null)
    {
        if (clipboardPut is not { } put || clipboard.Length == 0)
        {
            clipboardPut = null;
            return VimResult.Held;
        }
        clipboardPut = null;
        view ??= PlainView;
        breakEnds = view.KeepsFinalLineBreak;
        folded = view.Folded(text);
        Land(text, selections, view);
        return Put(VimRegisters.FromClipboard(clipboard), put.Before, put.Count, text, selections, view, put.CursorAfter);
    }

    /// <summary>Where a normal-mode caret may stand nearest the offset: on a character of its line, never past its last
    /// one, but at the start of an empty line, never on the empty line after a final line break that ends the text
    /// (<paramref name="breakEnds"/>, the file keeping one).</summary>
    public static int Settled(TextSnapshot text, int offset, bool breakEnds) => VimMotions.Settled(text, offset, breakEnds);

    /// <summary>Whether a file read or saved as this text keeps a final line break, as Vim sets 'eol' reading it: an
    /// empty file keeps one.</summary>
    public static bool KeepsFinalLineBreak(TextSnapshot saved) => saved.Length == 0 || saved[saved.Length - 1] == '\n';

    /// <summary>The lines a line stands for: itself, or a closed fold's, from the line it shows on to the last it hides.</summary>
    private (int First, int Last) Shown(int line) => TextEditing.ShownLine(line, folded);

    /// <summary>Where a normal-mode caret Vim leaves in what a closed fold hides stands: the end of the fold's first line,
    /// where the editor puts a caret folded away, and before its placeholder; any other offset as it is.</summary>
    private int OutOfFolds(TextSnapshot text, int offset)
    {
        int line = text.GetLineFromOffset(Math.Min(offset, text.Length));
        int first = Shown(line).First;
        return first < line ? text.GetLine(first).End : offset;
    }

    /// <summary>The carets as normal mode lets them stand, each on a character (<see cref="Settled(TextSnapshot, int, bool)"/>)
    /// with the column it aims for kept; a selection stays as it is, and the set itself where every caret already stands.</summary>
    public static SelectionSet Settled(TextSnapshot text, SelectionSet carets, bool breakEnds)
    {
        IReadOnlyList<Selection> items = carets.Items;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].IsEmpty && Settled(text, items[i].Caret, breakEnds) != items[i].Caret)
            {
                return carets.With(s => s.IsEmpty ? s with { Anchor = Settled(text, s.Caret, breakEnds), Caret = Settled(text, s.Caret, breakEnds) } : s);
            }
        }
        return carets;
    }

    /// <summary>Whether insert and replace mode's Right (<paramref name="forward"/>) or Left leaves a caret where it stands,
    /// at its line's end or start, which Vim's 'whichwrap' lets neither pass in those modes.</summary>
    public static bool StaysInLine(TextSnapshot text, int caret, bool forward)
    {
        LineSpan line = text.GetLine(text.GetLineFromOffset(caret));
        return caret == (forward ? line.End : line.Start);
    }

    /// <summary>Whether a line lies past the last line Vim's text holds, the empty line after a final line break the file
    /// keeps (<paramref name="breakEnds"/>), which insert and replace mode's Up and Down never reach, as Vim's buffer has
    /// no such line.</summary>
    public static bool PastLastLine(TextSnapshot text, int line, bool breakEnds) => line > VimMotions.LastLine(text, breakEnds);

    private static bool IsVimKey(string key) =>
        VimKeys.IsTyped(key) || key is VimKeys.Backspace or VimKeys.Enter or VimKeys.Delete or VimKeys.Tab or VimKeys.CtrlV or VimKeys.CtrlO or VimKeys.CtrlI
        or VimKeys.CtrlD or VimKeys.CtrlU or VimKeys.CtrlA or VimKeys.CtrlX or VimKeys.CtrlE or VimKeys.CtrlY or VimKeys.CtrlF or VimKeys.CtrlB or VimKeys.CtrlL;

    /// <summary>The count typed so far where nothing else is, 0 with none.</summary>
    private int CountOnly()
    {
        int count = 0;
        foreach (string key in pending)
        {
            if (key.Length != 1 || !char.IsAsciiDigit(key[0]))
            {
                return 0;
            }
            count = (int)Math.Min((long)count * 10 + (key[0] - '0'), int.MaxValue);
        }
        return count;
    }

    private VimResult Insert(TextSnapshot text, SelectionSet carets, Command command, string how, IVimView view)
    {
        Mode = VimMode.Insert;
        OpenAtCarets(text, carets, view);
        // Vim's undo of what insert mode types goes back to where it began typing.
        undoCursor = commandCaret is null ? null : CursorOf(text, carets.Primary.Caret);
        Begin(command, how, carets, text.Length);
        RememberBlock(text, carets);
        return new VimResult(true, carets);
    }

    /// <summary>Opens each closed fold a caret stands in, as insert and replace mode never type into a closed fold.</summary>
    private void OpenAtCarets(TextSnapshot text, SelectionSet carets, IVimView view)
    {
        if (folded.Count == 0)
        {
            return;
        }
        foreach (Selection caret in carets.Items)
        {
            if (Shown(text.GetLineFromOffset(Math.Min(caret.Caret, text.Length))) is var (first, last) && last > first)
            {
                view.OpenFold(text, first);
            }
        }
        folded = view.Folded(text);
    }

    /// <summary>An edit that ends in insert mode, the insert session beginning where it leaves the carets (a closed fold
    /// they stand in opened where the edit moves no line).</summary>
    private VimResult InsertAfter(TextSnapshot text, EditPlan plan, Command command, string how, IVimView? view = null)
    {
        if (view is not null && plan.Edits.All(e => !e.Text.Contains('\n', StringComparison.Ordinal) && text.GetLineFromOffset(e.Start) == text.GetLineFromOffset(e.End)))
        {
            OpenAtCarets(text, plan.Selections, view);
        }
        Mode = VimMode.Insert;
        Begin(command, how, plan.Selections, text.Length + plan.Edits.Sum(e => e.Text.Length - e.Length));
        RememberBlock(text.Apply(plan.Edits), plan.Selections);
        return new VimResult(true, Edits: [plan]);
    }

    /// <summary>A block's insert or change remembered as it begins (<see cref="blockStart"/>).</summary>
    private void RememberBlock(TextSnapshot text, SelectionSet carets)
    {
        int[] pads = blockPads ?? [];
        blockPads = null;
        blockStart = blockCorner is not null || blockChange
            ? (text, [.. carets.Items.Select(c => text.GetLineFromOffset(c.Caret)).Order()], pads)
            : null;
    }

    /// <summary>Each line of a block but its first as the session found it, where the session typed line breaks: the
    /// text with a line break goes on the first line alone, and a short line keeps no padding. Null where it typed none.</summary>
    private static EditPlan? OnFirstLineAlone(TextSnapshot text, SelectionSet carets, (TextSnapshot Text, int[] Lines, int[] Pads) start)
    {
        int count = start.Lines.Length;
        int added = text.LineCount - start.Text.LineCount;
        if (count < 2 || carets.Count != count || added <= 0 || added % count != 0)
        {
            return null;
        }
        // Each line a caret typed on became as many lines as every other did.
        int breaks = added / count;
        List<TextEdit> edits = [];
        for (int i = 1; i < count; i++)
        {
            LineSpan from = text.GetLine(start.Lines[i] + (breaks * i));
            LineSpan to = text.GetLine(start.Lines[i] + (breaks * i) + breaks);
            LineSpan was = start.Text.GetLine(start.Lines[i]);
            int pad = i < start.Pads.Length ? start.Pads[i] : 0;
            edits.Add(new TextEdit(from.Start, to.End - from.Start, start.Text.GetText(was.Start, was.Length - pad)));
        }
        return new EditPlan(edits, SelectionSet.Single(carets.Items.Min(c => c.Caret)), EditKind.Joined);
    }

    /// <summary>An insert session begun, by a key that moved the carets where <paramref name="moved"/>; only i, a, I, gI, A,
    /// o and O repeat what it types by their count.</summary>
    private void Begin(Command command, string how, SelectionSet carets, int length, bool moved = false)
    {
        inserting = new InsertSession(command.Keys, command.Count, how, carets.Items[0].Caret, length, carets.Count, carets.Items.Min(c => c.Caret)) { Moved = moved };
        lineBreaks = carets.Count == 1 ? [] : null;
        movedFrom = null;
        (lastTyped, restoredIndent) = (null, null);
    }

    /// <summary>An insert session: the command that began it and how, where its first caret began, the text's length and
    /// the carets then, the first of them, and the count to repeat its text by; <see cref="Moved"/> where a key that moved
    /// the carets began it (<see cref="FollowMoved"/>).</summary>
    private sealed record InsertSession(IReadOnlyList<string> Keys, int Count, string How, int First, int Length, int Carets, int Top)
    {
        public bool Moved { get; init; }

        /// <summary>The CTRL-W and CTRL-U that deleted past where the insert began, which . presses again before typing.</summary>
        public IReadOnlyList<string> Before { get; init; } = [];

        /// <summary>What it typed before each register's lines it put above its line, its typing since kept from the line's start.</summary>
        public IReadOnlyList<InsertStep> Steps { get; init; } = [];
    }

    /// <summary>What moved the carets in insert or replace mode, till the next key: the text and carets the arrow, Home,
    /// End, Page key or click found, and whether it begins a new insert wherever the carets then stand, as Home and End
    /// do, or only where they moved; <see cref="Made"/> where that text is what an edit of Vim mode's own makes of the
    /// host's, which holds it as a snapshot of its own.</summary>
    private sealed record MovedFrom(TextSnapshot Text, SelectionSet Carets, bool Always)
    {
        public bool Made { get; init; }
    }

    /// <summary>A key insert or replace mode takes: an arrow, Home, End or a Page key left to the keymap, which moves the
    /// carets, where they went the next key telling (<see cref="FollowMoved"/>); in insert mode Enter followed and Escape
    /// ending the session, the rest typed by the keymap; in replace mode typed over the text. <paramref name="made"/> where
    /// the text is what an edit of Vim mode's own made of the host's (<see cref="MovedFrom.Made"/>).</summary>
    private VimResult Typing([IdentifierOf(typeof(VimKeys))] string key, TextSnapshot text, SelectionSet selections, IVimView view, bool made)
    {
        if (puttingRegister)
        {
            return PutRegisterTyped(key, text, selections, view);
        }
        string? typedBefore = lastTyped;
        lastTyped = VimKeys.IsTyped(key) ? key : null;
        backspacedAt = key == VimKeys.Backspace ? selections.Primary.Caret : backspacedAt;
        if (key is VimKeys.Left or VimKeys.Right or VimKeys.Up or VimKeys.Down or VimKeys.Home or VimKeys.End or VimKeys.PageUp or VimKeys.PageDown)
        {
            movedFrom = new MovedFrom(text, selections, key is VimKeys.Home or VimKeys.End) { Made = made };
            return VimResult.Left;
        }
        // CTRL-C quits insert and replace mode as Escape does.
        key = key == VimKeys.CtrlC ? VimKeys.Escape : key;
        if (Mode == VimMode.Replace)
        {
            return PressReplace(key, text, selections, view);
        }
        switch (key)
        {
            case VimKeys.Enter when restoredIndent is not null:
                return new VimResult(true, Edits: [TypedBreak(text, selections, view)]);
            case VimKeys.Enter:
                FollowLineBreak(text, selections, view);
                break;
            case VimKeys.CtrlW or VimKeys.CtrlU:
                return DeletedBefore(key == VimKeys.CtrlW, text, selections);
            case VimKeys.CtrlD when typedBefore is "0" or "^" && IndentTakenAway(typedBefore, text, selections) is { } taken:
                return taken;
            case VimKeys.CtrlT or VimKeys.CtrlD:
                return Reindented(key == VimKeys.CtrlT, text, selections, view);
            case VimKeys.CtrlR:
                puttingRegister = true;
                return VimResult.Held;
            case VimKeys.CtrlO:
                return OneCommand(text, selections, view);
            case VimKeys.CtrlN or VimKeys.CtrlP:
                return new VimResult(true) { Request = new VimRequest(VimRequestKind.Complete, Count: key == VimKeys.CtrlN ? 1 : -1) };
        }
        return key == VimKeys.Escape ? LeaveInsert(text, selections, view) : VimResult.Left;
    }

    /// <summary>Set after CTRL-R in insert mode, while the register to put is still to be named.</summary>
    private bool puttingRegister;

    /// <summary>Where the caret stood as insert mode last left Backspace to the host, for what it took (<see cref="FollowBackspace"/>).</summary>
    private int backspacedAt;

    /// <summary>The host's own Backspace in an insert session of one caret took <paramref name="edits"/> (in the text before
    /// it, from <see cref="backspacedAt"/>): what it took of the text the insert began in moves the session's start and
    /// length, and one gone past that start is pressed again by . before what was typed, the insert's count dropped, as Vim's.</summary>
    private void FollowBackspace(IReadOnlyList<TextEdit> edits)
    {
        if (inserting is not { Carets: 1 } session)
        {
            return;
        }
        InsertSession taken = Taken(session, edits, backspacedAt);
        lineBreaks = taken.First == session.First ? lineBreaks : lineBreaks?.Select(b => (b.At - (session.First - taken.First), b.Indent)).ToList();
        bool past = edits.Any(e => e.Start < session.First);
        inserting = taken with
        {
            Count = past ? 0 : session.Count,
            Before = past ? [.. session.Before, VimKeys.Backspace] : session.Before,
        };
    }

    /// <summary>An insert session of one caret at <paramref name="caret"/> after <paramref name="edits"/> took text it began
    /// in: what went before its start moves its start (and its top), and that and what went from the caret on its length,
    /// as what it typed is what the text grew by at its start.</summary>
    private static InsertSession Taken(InsertSession session, IReadOnlyList<TextEdit> edits, int caret)
    {
        int before = edits.Sum(e => Math.Max(0, Math.Min(e.End, session.First) - e.Start));
        int after = edits.Sum(e => Math.Max(0, e.End - Math.Max(e.Start, caret)));
        int above = edits.Sum(e => Math.Max(0, Math.Min(e.End, session.Top) - e.Start));
        return session with { First = session.First - before, Top = session.Top - above, Length = session.Length - before - after };
    }

    /// <summary>The character insert mode's last key typed, which 0 CTRL-D and ^ CTRL-D read; null after any other key.</summary>
    private string? lastTyped;

    /// <summary>The indent ^ CTRL-D took away, which the session's next line break writes in place of the line's.</summary>
    private string? restoredIndent;

    /// <summary>0 CTRL-D and ^ CTRL-D (<paramref name="typed"/>): at each caret the 0 or ^ just typed before it taken away,
    /// then all the indent its line is left with, ^ keeping that indent for the next line break (<see cref="restoredIndent"/>);
    /// on the session's first line pressed again by . before what it typed. Null where a caret has no such character before it.</summary>
    private VimResult? IndentTakenAway(string typed, TextSnapshot text, SelectionSet selections)
    {
        List<TextEdit> edits = [];
        string? indent = null;
        foreach (Selection c in selections.Items)
        {
            LineSpan line = VimMotions.LineOf(text, c.Caret);
            if (c.Caret <= line.Start || text.GetText(c.Caret - 1, 1) != typed)
            {
                return null;
            }
            int end = TextNavigation.IndentEnd(text, line);
            if (end >= c.Caret - 1)
            {
                // Blank before it, the indent goes on past the caret through the blanks after it.
                int blanks = c.Caret;
                while (blanks < line.End && text[blanks] is ' ' or '\t')
                {
                    blanks++;
                }
                indent ??= text.GetText(line.Start, c.Caret - 1 - line.Start) + text.GetText(c.Caret, blanks - c.Caret);
                edits.Add(new TextEdit(line.Start, blanks - line.Start, string.Empty));
                continue;
            }
            indent ??= text.GetText(line.Start, end - line.Start);
            edits.Add(new TextEdit(line.Start, end - line.Start, string.Empty));
            edits.Add(new TextEdit(c.Caret - 1, 1, string.Empty));
        }
        restoredIndent = typed == "^" ? indent : null;
        int caret = selections.Primary.Caret;
        if (inserting is { Carets: 1 } one)
        {
            // On its first line . takes the indent away again.
            bool firstLine = !text.GetText(one.First, Math.Max(0, caret - one.First)).Contains('\n', StringComparison.Ordinal);
            inserting = Taken(one, edits, caret) with { Before = firstLine ? [.. one.Before, typed, VimKeys.CtrlD] : one.Before };
        }
        lastTyped = null;
        return new VimResult(true, Edits: [new EditPlan(edits, TextEditing.MapThrough(selections, edits), EditKind.Joined)]);
    }

    /// <summary>A line break typed in an insert session as Enter makes it (<see cref="FollowLineBreak"/>), its indent the one
    /// ^ CTRL-D took away where it took one.</summary>
    private EditPlan TypedBreak(TextSnapshot text, SelectionSet selections, IVimView view)
    {
        EditPlan plan = BreakPlan(text, selections, view);
        FollowLineBreak(text, selections, view);
        restoredIndent = null;
        return plan with { Kind = EditKind.Joined };
    }

    /// <summary>The edit Enter makes at each caret, its indent the one ^ CTRL-D took away where it took one.</summary>
    private EditPlan BreakPlan(TextSnapshot text, SelectionSet selections, IVimView view)
    {
        EditPlan plan = TextEditing.NewLine(text, selections, view.LineEnding, view.Indent, view.Markup);
        if (restoredIndent is not { } indent || plan.Split.Count > 0 || plan.Edits.Count != selections.Count
            || plan.Edits.Any(e => !e.Text.StartsWith(view.LineEnding, StringComparison.Ordinal) || !e.Text.AsSpan(view.LineEnding.Length).Trim(" \t").IsEmpty))
        {
            return plan;
        }
        List<TextEdit> edits = [.. plan.Edits.Select(e => e with { Text = view.LineEnding + indent })];
        List<Selection> carets = [];
        int moved = 0;
        foreach (TextEdit edit in edits)
        {
            carets.Add(Selection.At(edit.Start + moved + edit.Text.Length));
            moved += edit.Text.Length - edit.Length;
        }
        return plan with { Edits = edits, Selections = SelectionSet.Create(carets, selections.PrimaryIndex) };
    }

    /// <summary>The key pressed after CTRL-R before the register's name: CTRL-R, CTRL-O or CTRL-P; null for none.</summary>
    private string? puttingHow;

    /// <summary>CTRL-R's register named: a named or clipboard register's text (a-z, A-Z, 0-9, +; any after CTRL-O or
    /// CTRL-P) put as it is, as Neovim puts it, lines above the caret's line (<see cref="PutLinesAbove"/>; one line alone
    /// typed in but after CTRL-O or CTRL-P), else before each caret; another's typed in as the session's own, each line
    /// break as Enter makes it, its indent the line's. CTRL-R CTRL-R, CTRL-O and CTRL-P wait for the name; nothing for
    /// Escape or a register that holds none.</summary>
    private VimResult PutRegisterTyped([IdentifierOf(typeof(VimKeys))] string key, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (key is VimKeys.CtrlR or VimKeys.CtrlO or VimKeys.CtrlP)
        {
            puttingHow = key;
            return VimResult.Held;
        }
        puttingRegister = false;
        string? how = puttingHow;
        puttingHow = null;
        bool literally = how is VimKeys.CtrlO or VimKeys.CtrlP || key is [(>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '+'];
        if (key.Length != 1 || Registers.Get(key[0]) is not { Text.Length: > 0 } held)
        {
            return VimResult.Held;
        }
        string put = held.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
        // Neovim types a named register's one line in, as Vim types every register in; CTRL-O and CTRL-P put it above.
        literally &= !held.Linewise || how is VimKeys.CtrlO or VimKeys.CtrlP || put.Count(c => c == '\n') > 1;
        if (literally && held.Linewise)
        {
            if (inserting is { Carets: 1 } session)
            {
                // What it typed so far is a step . types again before the lines; its typing goes on from the line's start.
                string typed = TypedIn(session, text, selections) ?? string.Empty;
                (string made, int[] breaks) = BreaksIn(text, session.First, typed) is { } found && WithoutIndents(typed, found) is ({ } without, { } at) ? (without, at) : (typed, []);
                EditPlan lines = PutLinesAbove(put, how == VimKeys.CtrlP, text, selections, view);
                TextSnapshot after = text.Apply(lines.Edits);
                int start = lines.Selections.Primary.Caret;
                inserting = session with { First = start, Top = start, Length = after.Length, Steps = [.. session.Steps, new InsertStep(made, breaks, key[0], how == VimKeys.CtrlP)] };
                lineBreaks = [];
                return new VimResult(true, Edits: [lines]);
            }
            lineBreaks = null;
            return new VimResult(true, Edits: [PutLinesAbove(put, how == VimKeys.CtrlP, text, selections, view)]);
        }
        if (literally)
        {
            List<TextEdit> edits = [.. selections.Items.Select(c => new TextEdit(c.Caret, 0, put))];
            lineBreaks = null;
            SelectionSet after = SelectionSet.Create([.. selections.Items.Select((c, i) => Selection.At(c.Caret + ((i + 1) * put.Length)))], selections.PrimaryIndex);
            return new VimResult(true, Edits: [new EditPlan(edits, after, EditKind.Joined)]);
        }
        List<EditPlan> plans = [];
        string[] parts = put.Split('\n');
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0)
            {
                Typed(TypedBreak(text, selections, view));
            }
            if (parts[i].Length > 0)
            {
                Typed(TextEditing.Insert(text, selections, parts[i], EditKind.Joined));
            }
        }
        return plans.Count == 0 ? VimResult.Held : new VimResult(true, Edits: plans);

        void Typed(EditPlan plan)
        {
            plans.Add(plan);
            (text, selections) = (text.Apply(plan.Edits), plan.Selections);
        }
    }

    /// <summary>A step's register put again as CTRL-R put it: its lines above the caret's line where it holds lines, else its
    /// text before each caret as it is; null where it holds nothing.</summary>
    private EditPlan? StepPut(InsertStep step, TextSnapshot text, SelectionSet carets, IVimView view)
    {
        if (Registers.Get(step.Register) is not { Text.Length: > 0 } held)
        {
            return null;
        }
        string put = held.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
        return held.Linewise ? PutLinesAbove(put, step.Fitted, text, carets, view) : TextEditing.Insert(text, carets, LineEndings.In(put, view.LineEnding), EditKind.Joined);
    }

    /// <summary>A linewise register's lines put above each caret's line, as Neovim's CTRL-R puts them, each caret at the start
    /// of its line after them; their indent moved, where <paramref name="fitted"/> (CTRL-R CTRL-P), so the first line not blank
    /// takes the caret's line's, blank lines left empty.</summary>
    private static EditPlan PutLinesAbove(string put, bool fitted, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        List<TextEdit> edits = [];
        foreach (int line in selections.Items.Select(c => text.GetLineFromOffset(c.Caret)).Distinct())
        {
            LineSpan span = text.GetLine(line);
            string lines = fitted ? Fitted(put, TextNavigation.VisualColumn(text, TextNavigation.IndentEnd(text, span), view.Indent.TabWidth), view.Indent) : put;
            edits.Add(new TextEdit(span.Start, 0, LineEndings.In(lines, view.LineEnding)));
        }
        TextSnapshot after = text.Apply(edits);
        SelectionSet carets = selections.With(c => Selection.At(after.GetLineStart(after.GetLineFromOffset(TextEditing.MapOffset(c.Caret, edits, true)))));
        return new EditPlan(edits, carets, EditKind.Joined);

        // The lines' indent moved by as much as takes their first line not blank to the width given.
        static string Fitted(string lines, int width, IndentOptions indent)
        {
            string[] parts = lines.Split('\n');
            int Width(string part) => TextNavigation.ColumnAfter(part.AsSpan(0, part.Length - part.TrimStart(' ', '\t').Length), 0, indent.TabWidth);
            int shift = parts.FirstOrDefault(p => p.Trim(' ', '\t').Length > 0) is { } first ? width - Width(first) : 0;
            return string.Join('\n', parts.Select(p => p.Trim(' ', '\t').Length == 0 ? p.Length == 0 ? p : string.Empty
                : IndentOf(Math.Max(0, Width(p) + shift), indent) + p.TrimStart(' ', '\t')));
        }
    }

    /// <summary>Insert mode's CTRL-W (<paramref name="word"/>) and CTRL-U: at each caret the word before it, the white
    /// before that word too, or all typed before it on its line, else all but the line's indent, stopping once where the
    /// insert began; at a line's start the line break before it, joining the lines. A deletion reaching the insert's start
    /// drops its count, and one past it begins the insert again where it stopped.</summary>
    private VimResult DeletedBefore(bool word, TextSnapshot text, SelectionSet selections)
    {
        int start = inserting is { Carets: 1 } session ? session.First : -1;
        List<TextEdit> edits = [];
        foreach (Selection s in selections.Items)
        {
            int caret = s.Caret;
            int number = text.GetLineFromOffset(caret);
            LineSpan line = text.GetLine(number);
            int from;
            if (caret == line.Start)
            {
                if (number == 0)
                {
                    continue;
                }
                from = text.GetLine(number - 1).End;
            }
            else if (word)
            {
                from = caret;
                while (from > line.Start && text[from - 1] is ' ' or '\t')
                {
                    from--;
                }
                int kind = from > line.Start ? VimMotions.KindAt(text, from - 1, bigWord: false) : 0;
                while (kind != 0 && from > line.Start && VimMotions.KindAt(text, from - 1, bigWord: false) == kind)
                {
                    from--;
                }
                from = start >= 0 && start < caret && from < start ? start : from;
            }
            else
            {
                int indent = TextNavigation.IndentEnd(text, line);
                from = start > line.Start && start < caret ? start : caret > indent ? indent : line.Start;
            }
            if (edits.Count > 0 && edits[^1].End > from)
            {
                continue;
            }
            edits.Add(new TextEdit(from, caret - from, string.Empty));
        }
        if (edits.Count == 0)
        {
            return VimResult.Held;
        }
        if (inserting is { Carets: 1 } reached && edits[0].Start <= reached.First)
        {
            // Reaching where the insert began, it is typed once whatever its count.
            inserting = reached with { Count = 0 };
        }
        if (inserting is { Carets: 1 } one && edits[0].Start < one.First)
        {
            // Gone past where the insert began, it begins again where the deletion stopped, . deleting as much again first.
            int shorter = one.First - edits[0].Start;
            inserting = one with { First = edits[0].Start, Top = edits[0].Start, Length = one.Length - shorter, Before = [.. one.Before, word ? VimKeys.CtrlW : VimKeys.CtrlU] };
        }
        lineBreaks = null;
        return new VimResult(true, Edits: [new EditPlan(edits, TextEditing.MapThrough(selections, edits), EditKind.Joined)]);
    }

    /// <summary>Insert mode's CTRL-T and CTRL-D (<paramref name="right"/> false): the indent of each caret's line moved a
    /// shiftwidth on or back, rounded to a shiftwidth, the carets kept on their text.</summary>
    private VimResult Reindented(bool right, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        IndentOptions indent = view.Indent;
        int size = Math.Max(1, indent.Size);
        List<TextEdit> edits = [];
        foreach (int number in selections.Items.Select(s => text.GetLineFromOffset(s.Caret)).Distinct())
        {
            LineSpan line = text.GetLine(number);
            int end = TextNavigation.IndentEnd(text, line);
            int width = TextNavigation.VisualColumn(text, end, indent.TabWidth);
            int wanted = right ? (width / size + 1) * size : Math.Max(0, (width - 1) / size * size);
            string made = IndentOf(wanted, indent);
            if (made != text.GetText(line.Start, end - line.Start))
            {
                edits.Add(new TextEdit(line.Start, end - line.Start, made));
            }
        }
        if (edits.Count == 0)
        {
            return VimResult.Held;
        }
        FollowEdits(edits, selections.Primary.Caret);
        return new VimResult(true, Edits: [new EditPlan(edits, TextEditing.MapThrough(selections, edits), EditKind.Joined)]);
    }

    /// <summary>A click about to place the carets, which stand at <paramref name="carets"/> in <paramref name="text"/>: in
    /// insert and replace mode the next key begins a new insert where they then stand, as after an arrow
    /// (<see cref="FollowMoved"/>), unless an arrow's move already waits for it.</summary>
    public void FollowClick(TextSnapshot text, SelectionSet carets)
    {
        if (Mode is VimMode.Insert or VimMode.Replace && movedFrom is null)
        {
            movedFrom = new MovedFrom(text, carets, Always: false);
        }
    }

    /// <summary>The key after one insert or replace mode left to move the carets, or after a click (<see cref="movedFrom"/>):
    /// where they moved, or Home or End was pressed, the insert so far ends where the move found it, as Vim's ends there
    /// (<see cref="EndTyping"/>, <see cref="EndOver"/>), and a new one begins where the carets stand, as i begins one, its
    /// undo going back there, replace mode typing over on; an indent the insert left alone on a line a caret moved off goes
    /// (the plan given), as Vim's autoindent takes it back. A block's insert goes on whole.</summary>
    private EditPlan? FollowMoved(TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (movedFrom is not { } moved)
        {
            return null;
        }
        movedFrom = null;
        bool stayed = selections.Items.Select(c => (c.Anchor, c.Caret)).SequenceEqual(moved.Carets.Items.Select(c => (c.Anchor, c.Caret)));
        bool unchanged = moved.Made ? text.Length == moved.Text.Length : ReferenceEquals(text, moved.Text);
        if (blockStart is not null || !unchanged || (stayed && !moved.Always) || (Mode == VimMode.Replace ? replacing is null : inserting is null))
        {
            return null;
        }
        EditPlan? leftBlank = null;
        if (Mode == VimMode.Replace && replacing is { } over)
        {
            leftBlank = Unindented(text, Leaving(moved.Carets, selections, text, IndentsLeft()), selections);
            EndOver(over, text, moved.Carets);
        }
        else if (inserting is { } session)
        {
            leftBlank = LeftIndented(session, TypedIn(session, text, moved.Carets)) ? Unindented(text, Leaving(moved.Carets, selections, text), selections) : null;
            EndTyping(session, text, moved.Carets, leftBlank is not null);
        }
        LandMarks(text, view);
        NoteNamedMarks(text, view);
        TextSnapshot after = leftBlank is null ? text : text.Apply(leftBlank.Edits);
        SelectionSet carets = leftBlank?.Selections ?? selections;
        Command again = new(["i"], 0, null, null, "i", null);
        if (Mode == VimMode.Replace)
        {
            BeginOver(again, after, carets, moved: true);
        }
        else
        {
            Begin(again, "i", carets, after.Length, moved: true);
        }
        undoCursor = carets.HasMultiple ? null : CursorOf(after, carets.Primary.Caret);
        stepBefore = view.UndoStep;
        return leftBlank;
    }

    /// <summary>The carets of <paramref name="from"/> a move to <paramref name="to"/> took off their lines, of those
    /// <paramref name="which"/> names where given; null with none.</summary>
    private static SelectionSet? Leaving(SelectionSet from, SelectionSet to, TextSnapshot text, bool[]? which = null)
    {
        if (from.Count != to.Count)
        {
            return null;
        }
        List<Selection> leaving = [.. from.Items.Where((c, i) => (which is null || (i < which.Length && which[i]))
            && text.GetLineFromOffset(c.Caret) != text.GetLineFromOffset(to.Items[i].Caret))];
        return leaving.Count == 0 ? null : SelectionSet.Create(leaving, 0);
    }

    /// <summary>Whether an insert session that typed <paramref name="typed"/> leaves an indent alone on the line it stands
    /// on, which Vim's autoindent takes back as insert mode ends or the cursor leaves the line: an o, O or cc that typed
    /// nothing, or what was typed ending with a line break and blanks.</summary>
    private static bool LeftIndented(InsertSession? session, string? typed) =>
        session is { How: "o" or "O" or "cc" } && typed == string.Empty || typed is not null && BlankAfterBreak(typed);

    /// <summary>What an insert session typed kept for . to type again and marked [ ] and . (<see cref="TypedMarks"/>), as it
    /// ends at <paramref name="carets"/> in <paramref name="text"/> with no edit of its own, the indent it left alone on a
    /// line kept out where it goes (<paramref name="unindented"/>); one a move began that typed nothing leaves both to the
    /// insert before it.</summary>
    private void EndTyping(InsertSession session, TextSnapshot text, SelectionSet carets, bool unindented)
    {
        string? typed = TypedIn(session, text, carets);
        if (session is { Moved: true, Before.Count: 0, Steps.Count: 0 } && typed is "")
        {
            return;
        }
        List<(int At, string Indent)>? breaks = session.Carets == 1 && typed is not null ? BreaksIn(text, session.First, typed) : null;
        KeepTyped(session, unindented && typed is not null ? TrimLastIndent(typed) : typed, breaks);
        changeExtent = null;
        if (BegunAt(session, text) is not { } startedAt)
        {
            return;
        }
        if (session.Carets > 1)
        {
            TypedOnLines(session.How, typed, startedAt, text, carets);
        }
        else
        {
            TypedMarks(session.How, typed, startedAt, text, carets);
        }
    }

    /// <summary>What the session typed by the time the text is <paramref name="text"/> with the carets
    /// <paramref name="selections"/>, its line breaks "\n": what the text grew by at its first caret, else (a line break
    /// that took the blanks after it making the lengths differ) what stands before the first caret; null where neither reads.</summary>
    private static string? TypedIn(InsertSession session, TextSnapshot text, SelectionSet selections)
    {
        if (selections.Count != session.Carets)
        {
            return null;
        }
        if (text.Length >= session.Length && (text.Length - session.Length) % session.Carets == 0 && session.First + ((text.Length - session.Length) / session.Carets) <= text.Length)
        {
            return text.GetText(session.First, (text.Length - session.Length) / session.Carets).Replace("\r\n", "\n", StringComparison.Ordinal);
        }
        return selections.Items.Min(c => c.Caret) is int top && top >= session.Top ? text.GetText(session.Top, top - session.Top).Replace("\r\n", "\n", StringComparison.Ordinal) : null;
    }

    /// <summary>Where the session's first caret began typing, its line and column in <paramref name="text"/>, an opened
    /// line's start for o and O, for [ (<see cref="TypedMarks"/>); null past the text's end.</summary>
    private static (int Line, int Column)? BegunAt(InsertSession session, TextSnapshot text) =>
        session.First <= text.Length && text.GetLineFromOffset(session.First) is int began
            ? (began, session.How is "o" or "O" ? 0 : session.First - text.GetLineStart(began)) : null;

    /// <summary>What the session typed kept for . to type again as its command does, each line break it made again as Enter
    /// makes it where <paramref name="breaks"/> reads them.</summary>
    private void KeepTyped(InsertSession begun, string? typed, List<(int At, string Indent)>? breaks) =>
        lastChange = typed is not null && breaks is { Count: > 0 } && WithoutIndents(typed, breaks) is ({ } made, { } at)
            ? new ChangeMade(begun.Keys, begun.Count, made, changeExtent) { Breaks = at, Before = begun.Before, Steps = begun.Steps }
            : new ChangeMade(begun.Keys, begun.Count, typed ?? string.Empty, changeExtent) { Before = begun.Before, Steps = begun.Steps };

    /// <summary>Each line break Enter made in the insert session of one caret, where it put it and the indent it wrote after
    /// it; null where the session's text is kept as it stands (several carets, a break that wrote more, the host's edits).</summary>
    private List<(int At, string Indent)>? lineBreaks;

    /// <summary>Enter in an insert session, as the editor makes it: the blanks it takes after the carets leave the text
    /// shorter than what was typed, so the session's length goes down by them, and a break that writes only its indent is
    /// kept (<see cref="lineBreaks"/>).</summary>
    private void FollowLineBreak(TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (inserting is not { } session)
        {
            return;
        }
        EditPlan plan = BreakPlan(text, selections, view);
        inserting = session with { Length = session.Length - plan.Edits.Sum(e => e.Length) };
        if (lineBreaks is not null && plan is { Split: [], Edits: [{ } edit] } && edit.Text.StartsWith(view.LineEnding, StringComparison.Ordinal)
            && edit.Text.AsSpan(view.LineEnding.Length).Trim(" \t").IsEmpty && (lineBreaks.Count == 0 || lineBreaks[^1].At < edit.Start))
        {
            lineBreaks.Add((edit.Start, edit.Text[view.LineEnding.Length..]));
            return;
        }
        lineBreaks = null;
    }

    /// <summary>Edits the host made in an insert session of one caret at <paramref name="caret"/> (its formatting of what was
    /// typed, of a block left), sorted and apart in the text before them: what they change before the session's start moves
    /// it, and after the caret is no typing, so . types again what the session's keys did; one taking in that start makes
    /// what it writes typed from there.</summary>
    public void FollowEdits(IReadOnlyList<TextEdit> edits, int caret)
    {
        if (inserting is not { Carets: 1 } session)
        {
            return;
        }
        lineBreaks = null;
        int first = session.First;
        int length = session.Length;
        int moved = 0;
        foreach (TextEdit edit in edits)
        {
            if (edit.End <= session.First)
            {
                moved += edit.Text.Length - edit.Length;
            }
            else if (edit.Start >= caret)
            {
                length += edit.Text.Length - edit.Length;
            }
            else if (edit.Start < session.First)
            {
                length -= session.First - edit.Start;
                first = edit.Start;
            }
        }
        inserting = session with { First = first + moved, Length = length + moved, Top = first + moved };
    }

    /// <summary>Escape in insert mode: the carets step back onto the text, a line the session indented and left blank loses
    /// its indent, a count repeats what it typed, and what it typed is kept for . to type again.</summary>
    private VimResult LeaveInsert(TextSnapshot text, SelectionSet selections, IVimView view, bool stepBack = true)
    {
        Mode = VimMode.Normal;
        InsertSession? session = inserting;
        inserting = null;
        movedFrom = null;
        // A block's session, which marks what it wrote as a block (TypedOnLines) unless it typed a line break.
        bool block = blockStart is not null;
        if (blockStart is { } blockBegun && !blockChange && selections.Count == blockBegun.Lines.Length)
        {
            // Vim keeps a block's I or A as its first line's typing and a copy below, redo leaving . on the second; one line, or a line break typed, as the first line's.
            int blockTop = blockBegun.Lines[0];
            undoLines = text.LineCount > blockBegun.Text.LineCount ? new UndoLines(blockTop, blockTop)
                : blockBegun.Lines.Length == 1 ? new UndoLines(blockTop, blockTop) { UndoPast = 1, RedoPast = 1 }
                : new UndoLines(blockTop, blockBegun.Lines[^1]) { RedoDot = UndoDot.Next };
        }
        string? typed = session is null ? null : TypedIn(session, text, selections);
        // One a move began that typed nothing leaves . and the marks [ ] and . to the insert before it.
        bool keeps = session is not { Moved: true } || typed is not "" || session.Before.Count > 0 || session.Steps.Count > 0;
        List<(int At, string Indent)>? breaks = session is { Carets: 1 } one && typed is not null ? BreaksIn(text, one.First, typed) : null;
        // The lines the block's session began on, past which a line break it typed went.
        int lines = blockStart?.Text.LineCount ?? text.LineCount;
        (int Line, int Column)? typingFrom = session is null ? null : BegunAt(session, text);
        List<EditPlan> plans = [];
        if (blockStart is { } start && text.LineCount > start.Text.LineCount)
        {
            // A block's session that typed a line break leaves its cursor where typing ended.
            if (OnFirstLineAlone(text, selections, start) is { } alone)
            {
                plans.Add(alone);
                (text, selections) = (text.Apply(alone.Edits), alone.Selections);
            }
            (blockCorner, blockChange) = (null, false);
        }
        if (blockStart is { } padded && typed is "" && selections.Count == padded.Pads.Length && padded.Pads.Skip(1).Any(pad => pad > 0))
        {
            // A block's A that typed nothing pads only its first line.
            List<TextEdit> unpadded = [.. selections.Items.Skip(1).Select((c, i) => (c.Caret, Pad: padded.Pads[i + 1])).Where(p => p.Pad > 0)
                .Select(p => new TextEdit(p.Caret - p.Pad, p.Pad, string.Empty))];
            EditPlan kept = new(unpadded, TextEditing.MapThrough(selections, unpadded), EditKind.Joined);
            plans.Add(kept);
            (text, selections) = (text.Apply(kept.Edits), kept.Selections);
        }
        if (blockCutPads is { } cuts && typed is "" && selections.Count == cuts.Length)
        {
            // A block's I that typed nothing leaves no spaces before the characters its edge cut.
            List<TextEdit> uncut = [.. selections.Items.Select((c, i) => (c.Caret, Pad: cuts[i])).Where(p => p.Pad > 0).Select(p => new TextEdit(p.Caret - p.Pad, p.Pad, string.Empty))];
            EditPlan kept = new(uncut, TextEditing.MapThrough(selections, uncut), EditKind.Joined);
            plans.Add(kept);
            (text, selections) = (text.Apply(kept.Edits), kept.Selections);
        }
        if (blockCutRest is { } rest && typed is { } cutTyped && !cutTyped.Contains('\n', StringComparison.Ordinal) && cutTyped.Length > rest.Skip && rest.Places.Length > 0)
        {
            // A block's I that went in before a character its edge cut on its first line types on the lines below what it typed past the columns cut.
            List<TextEdit> copies = [.. rest.Places.Select(p => new TextEdit(text.GetLineStart(p.Line) + p.Offset, 0, cutTyped[rest.Skip..]))];
            EditPlan copied = new(copies, TextEditing.MapThrough(selections, copies), EditKind.Joined);
            plans.Add(copied);
            (text, selections) = (text.Apply(copied.Edits), copied.Selections);
        }
        blockCutRest = null;
        blockCutPads = null;
        blockStart = null;
        if (typingIntoEmptied && typed is "" && text.Length == view.LineEnding.Length && text.GetText(0, text.Length) == view.LineEnding)
        {
            // Typing nothing into an emptied text leaves it emptied.
            EditPlan emptied = new([new TextEdit(0, text.Length, string.Empty)], SelectionSet.Single(0), EditKind.Joined);
            plans.Add(emptied);
            (text, selections) = (text.Apply(emptied.Edits), emptied.Selections);
        }
        typingIntoEmptied = false;
        // A line the session indented and left blank loses its indent, as Vim's autoindent takes back.
        bool indents = LeftIndented(session, typed);
        int[]? indentAims = null;
        if (indents && Unindented(text, selections) is { } unindent)
        {
            // j and k go on aiming for the column the indent took the caret to.
            indentAims = [.. selections.Items.Select(c => TextNavigation.VisualColumn(text, c.Caret, view.Indent.TabWidth))];
            plans.Add(unindent);
            (text, selections) = (text.Apply(unindent.Edits), unindent.Selections);
            typed = typed is null ? null : TrimLastIndent(typed);
        }
        if (session is { Count: > 1, How: not ("c" or "cc") } counted && typed is not null && (typed.Length > 0 || counted.How is "o" or "O" || counted.Steps.Count > 0))
        {
            (string Text, int[] Breaks)? entered = breaks is { Count: > 0 } ? WithoutIndents(typed, breaks) : null;
            int each = typed.Length + counted.Steps.Sum(step => step.Typed.Length + 1);
            for (int i = 1; i < Math.Min(counted.Count, Math.Max(2, MostRepeatedText / Math.Max(1, each))); i++)
            {
                if (counted.How is "o" or "O")
                {
                    // Each line again as o opens it, indented only where text goes on it.
                    EditPlan line = typed.Length == 0
                        ? TextEditing.Insert(text, selections.With(c => Selection.At(VimMotions.LineOf(text, c.Caret).End)), view.LineEnding, EditKind.Joined)
                        : TextEditing.StartNewLine(text, selections, view.LineEnding, view.Indent, above: false, view.Markup) with { Kind = EditKind.Joined };
                    plans.Add(line);
                    (text, selections) = (text.Apply(line.Edits), line.Selections);
                }
                foreach (InsertStep step in counted.Steps)
                {
                    // What it typed before each register's lines, and the lines put above again.
                    TypedAgain(step.Typed, step.Breaks);
                    if (StepPut(step, text, selections, view) is { } putAgain)
                    {
                        plans.Add(putAgain);
                        (text, selections) = (text.Apply(putAgain.Edits), putAgain.Selections);
                    }
                }
                if (typed.Length > 0 && entered is ({ } made, { } at))
                {
                    // Each line break Enter made is made again as Enter makes it, as . does.
                    TypedAgain(made, at);
                }
                else if (typed.Length > 0)
                {
                    EditPlan again = TextEditing.Insert(text, selections, LineEndings.In(typed, view.LineEnding), EditKind.Joined);
                    plans.Add(again);
                    (text, selections) = (text.Apply(again.Edits), again.Selections);
                }
            }
            if (entered is not null && indents && Unindented(text, selections) is { } blankAgain)
            {
                // The last line the count's Enter indented and left blank loses its indent too.
                plans.Add(blankAgain);
                (text, selections) = (text.Apply(blankAgain.Edits), blankAgain.Selections);
            }
        }

        void TypedAgain(string made, IReadOnlyList<int> at)
        {
            int from = 0;
            foreach (int place in at.Append(made.Length))
            {
                if (place > from)
                {
                    EditPlan part = TextEditing.Insert(text, selections, made[from..place], EditKind.Joined);
                    plans.Add(part);
                    (text, selections) = (text.Apply(part.Edits), part.Selections);
                }
                if (place < made.Length)
                {
                    EditPlan broken = TextEditing.NewLine(text, selections, view.LineEnding, view.Indent, view.Markup) with { Kind = EditKind.Joined };
                    plans.Add(broken);
                    (text, selections) = (text.Apply(broken.Edits), broken.Selections);
                }
                from = place + 1;
            }
        }
        if (session is { } begun && !replaying && keeps)
        {
            KeepTyped(begun, typed, breaks);
        }
        changeExtent = null;
        Stopped(text, selections);
        if (session is { } typing && typingFrom is { } startedAt && keeps)
        {
            if (block && text.LineCount > lines && selections.Items.Min(c => c.Caret) is int stop && stop >= typing.First)
            {
                // Its line break went on its first line alone, as one caret's typing goes.
                TypedMarks(typing.How, text.GetText(typing.First, stop - typing.First).Replace("\r\n", "\n", StringComparison.Ordinal), startedAt, text, selections);
            }
            else if (block || typing.Carets > 1)
            {
                TypedOnLines(typing.How, typed, startedAt, text, selections);
            }
            else
            {
                TypedMarks(typing.How, typed, startedAt, text, selections);
            }
        }
        SelectionSet stepped = selections.With(c =>
        {
            // A caret after a closed fold (the end of the last line it hides) steps back from the end of the line it shows on.
            int at = plans.Count == 0 ? OutOfFolds(text, c.Caret) : c.Caret;
            return Selection.At(Settled(text, stepBack ? Math.Max(VimMotions.StepBack(text, at), VimMotions.LineOf(text, at).Start) : at, breakEnds));
        });
        // A block's insert that typed nothing steps back from its first line's place, as any insert's Escape does.
        SelectionSet back = blockCorner is { } corner && corner <= text.Length
            ? typed is "" ? SelectionSet.Single(stepped.Items.MinBy(c => c.Caret)) : SelectionSet.Single(Settled(text, corner, breakEnds))
            : stepped;
        if (blockChange)
        {
            // A block's change leaves its one cursor where typing ended on the first line it changed.
            back = SelectionSet.Single(back.Items.MinBy(c => c.Caret));
        }
        (blockCorner, blockChange) = (null, false);
        if (indentAims is { } columns && plans.Count == 1 && columns.Length == back.Count)
        {
            (wantedFor, wanted) = (back, columns);
        }
        if (plans.Count == 0)
        {
            return new VimResult(true, back);
        }
        plans[^1] = plans[^1] with { Selections = back };
        return new VimResult(true, Edits: [.. plans.Select(p => p with { Kind = EditKind.Joined })]);
    }

    /// <summary>Where insert or replace mode stops: its first caret, in the text the edits that end it make.</summary>
    private void Stopped(TextSnapshot text, SelectionSet carets) => LandAt('^', text, carets.Items.Min(c => c.Caret));

    /// <summary>[ and ] about what an insert session wrote, from where it began to where it stopped, and . at the start of what
    /// it typed after its last line break and the indent there (at that break where it typed nothing more), at its beginning
    /// where it typed nothing but changed the text (c, o and O, their kin too).</summary>
    private void TypedMarks(string how, string? typed, (int Line, int Column) begun, TextSnapshot text, SelectionSet carets)
    {
        int stop = carets.Items.Min(c => c.Caret);
        LandAt('[', begun.Line, begun.Column);
        LandAt(']', text, stop);
        if (typed is null || (typed.Length == 0 && how is "c" or "cc" or "o" or "O"))
        {
            LandAt('.', begun.Line, begun.Column);
            return;
        }
        int lastBreak = typed.LastIndexOf('\n');
        int last = lastBreak < 0 ? typed.Length : typed.AsSpan(lastBreak + 1).TrimStart(" \t").Length;
        if (lastBreak >= 0 && last == 0)
        {
            LandAt('.', text, text.GetLine(Math.Max(0, text.GetLineFromOffset(stop) - 1)).End);
        }
        else if (last > 0)
        {
            LandAt('.', text, stop - last);
        }
    }

    /// <summary>[ ] and . about what a block's session (I, A or a change) wrote: [ where its first caret began, ] where its
    /// last stopped for I and A, where its first stopped for a change, and . at the start of the line after the first where
    /// it typed anything, for a change only where it typed on several lines, else where it began.</summary>
    private void TypedOnLines(string how, string? typed, (int Line, int Column) begun, TextSnapshot text, SelectionSet carets)
    {
        LandAt('[', begun.Line, begun.Column);
        LandAt(']', text, how is "I" or "A" ? carets.Items.Max(c => c.Caret) : carets.Items.Min(c => c.Caret));
        if (typed is not "" && (how is "I" or "A" || carets.Count > 1))
        {
            LandAt('.', begun.Line + 1, 0);
        }
        else if (how == "c")
        {
            LandAt('.', begun.Line, begun.Column);
        }
    }

    /// <summary>The mark <paramref name="name"/> to set at <paramref name="offset"/> of <paramref name="after"/>, the text the
    /// command's edits make, once they are the text's.</summary>
    private void LandAt(char name, TextSnapshot after, int offset)
    {
        int at = Math.Clamp(offset, 0, after.Length);
        int line = after.GetLineFromOffset(at);
        LandAt(name, line, at - after.GetLineStart(line));
    }

    /// <summary>The mark <paramref name="name"/> to set at a line and column of the text the command's edits make, the column
    /// past the line's end standing at that end.</summary>
    private void LandAt(char name, int line, int column)
    {
        landing.RemoveAll(mark => mark.Name == name);
        landing.Add((name, line, column));
    }

    /// <summary>The marks the last command's edits move, now that they are the text's (<see cref="landing"/>), ' after an
    /// operator over a jump (<see cref="LandJump"/>), and those the host's change since sets: an undo's or redo's
    /// (<see cref="Undone"/>), the layout = asked for (<see cref="LaidOut"/>).</summary>
    private void Land(TextSnapshot text, SelectionSet selections, IVimView view)
    {
        LandJump(text, selections, view);
        if (replaying)
        {
            // . presses its keys on texts its edits are still making: they land once it is done.
            return;
        }
        LandMarks(text, view);
        IReadOnlyList<VimHostChange> heard = view.TakeChanges();
        KeepUndoLines(view, heard);
        if (heard.Count > 0 && ReferenceEquals(heard[^1].After, text))
        {
            // The undos and redos since the host's last other change, each in turn; that change's own words of none.
            int from = heard.Count;
            while (from > 0 && heard[from - 1].Reason != ChangeReason.Edit)
            {
                from--;
            }
            if (from < heard.Count)
            {
                Undone([.. heard.Skip(from)], text, selections.Primary.Caret, view);
            }
            else if (heard[^1].Edits.Count > 0)
            {
                LaidOut(heard[^1], text, view);
            }
        }
        if (Mode is not (VimMode.Insert or VimMode.Replace))
        {
            NoteNamedMarks(text, view);
        }
    }

    /// <summary>The marks the last command sets (<see cref="landing"/>) set on the text its edits made, and where its change's
    /// undo leaves the cursor taken from its [ where the command said none.</summary>
    private void LandMarks(TextSnapshot text, IVimView view)
    {
        undoCursor ??= Begun();
        foreach ((char name, int number, int column) in landing)
        {
            if (name is >= 'A' and <= 'Z')
            {
                // An uppercase mark a delete kept by its line's number keeps its column too, past the text's end as well.
                view.SetMarkAt(name, number, column, text);
                continue;
            }
            if (number > VimMotions.LastLine(text, breakEnds))
            {
                // A mark on a line past the text's end, where a delete to the end leaves [, goes nowhere.
                view.EraseMark(name);
                continue;
            }
            LineSpan line = text.GetLine(number);
            view.SetMark(name, (int)Math.Min(line.Start + (long)column, line.End), text);
        }
        landing.Clear();
    }

    /// <summary>The lowercase marks Vim's undo keeps with each step of the host's undo Vim mode made, as they stood before
    /// it, and as they stood as its undo began, which its undo and its redo put back (<see cref="Undone"/>).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, KeptMarks> StepMarks = new();

    /// <summary>The lowercase marks as the command under way found them, each at its line and column, noted as each key of
    /// normal and visual mode begins.</summary>
    private readonly List<(char Name, int Line, int Column)> namedMarks = [];

    /// <summary>The lowercase marks a step's undo puts back, and those its redo puts back once an undo of it noted them.</summary>
    private sealed class KeptMarks((char Name, int Line, int Column)[] before)
    {
        public (char Name, int Line, int Column)[] Before { get; } = before;

        public (char Name, int Line, int Column)[]? Redone { get; set; }
    }

    /// <summary>The lowercase marks noted as they stand in <paramref name="text"/> (<see cref="namedMarks"/>).</summary>
    private void NoteNamedMarks(TextSnapshot text, IVimView view)
    {
        namedMarks.Clear();
        for (char name = 'a'; name <= 'z'; name++)
        {
            if (view.Mark(name, text) is int at)
            {
                namedMarks.Add(MarkPlace(text, name, at));
            }
        }
    }

    /// <summary>A mark at <paramref name="offset"/> of <paramref name="text"/> as its line and column there.</summary>
    private static (char Name, int Line, int Column) MarkPlace(TextSnapshot text, char name, int offset)
    {
        int at = Math.Min(offset, text.Length);
        int line = text.GetLineFromOffset(at);
        return (name, line, at - text.GetLineStart(line));
    }

    /// <summary>The marks the host's undos and redos (<paramref name="steps"/>, in turn) leave, as Vim's: each carried by its
    /// line; on a line a step put other lines in place of taken away, an uppercase one kept at that place's first line; a
    /// step's kept lowercase marks put back as it stood before (an undo) or as its undo began (a redo); ' set where the caret
    /// stood as each began, but where it stands there again while ' is set, or where its line went. Where the host noted
    /// no marks as it began, only the last step's lowercase marks go back.</summary>
    private void FollowMarks(IReadOnlyList<VimHostChange> steps, TextSnapshot text, int caret, IVimView view)
    {
        if (steps[0].Marks is not { } noted)
        {
            PutBack(steps[^1], text, view);
            return;
        }
        Dictionary<char, (int Line, int Column)?> marks = [];
        foreach ((char name, int offset) in noted)
        {
            if (Erased.Contains(name, StringComparison.Ordinal))
            {
                (char _, int line, int column) = MarkPlace(steps[0].Before, name, offset);
                marks[name] = (line, column);
            }
        }
        (char _, int caretLine, int caretColumn) = MarkPlace(steps[0].Before, ' ', steps[0].CaretBefore);
        for (int i = 0; i < steps.Count; i++)
        {
            VimHostChange step = steps[i];
            bool redo = step.Reason == ChangeReason.Redo;
            KeptMarks? kept = step.Step is { } made && StepMarks.TryGetValue(made, out KeptMarks? found) ? found : null;
            if (!redo && kept is not null)
            {
                kept.Redone = [.. marks.Where(mark => mark.Key is >= 'a' and <= 'z' && mark.Value is not null).Select(mark => (mark.Key, mark.Value!.Value.Line, mark.Value!.Value.Column))];
            }
            List<List<(int First, int Last, int WasFirst, int WasLast)>> passes = Passes(step, redo);
            int lastLine = VimMotions.LastLine(step.After, breakEnds);
            foreach (char name in marks.Keys.ToList())
            {
                if (marks[name] is not { } place)
                {
                    continue;
                }
                if (step.Before.Length == 0)
                {
                    // A step into an emptied text puts its lines in place of its one empty line, whose marks stay as they are.
                    marks.Remove(name);
                    continue;
                }
                (int line, bool gone) = Carried(passes, place.Line);
                marks[name] = !gone || name is >= 'A' and <= 'Z' ? (line, place.Column) : null;
            }
            (int Line, int Column) now = MarkPlace(step.After, ' ', i == steps.Count - 1 ? caret : step.CaretAfter ?? caret) is var (_, l, c) ? (l, c) : default;
            (int carried, bool caretGone) = Carried(passes, caretLine);
            bool jumpSet = marks.TryGetValue('\'', out (int, int)? jump) && jump is not null;
            if (caretGone ? !jumpSet : !((carried, caretColumn) == now && jumpSet))
            {
                // ' goes where the caret stood, with its line where that went, unless it stands as it was where it is again.
                marks['\''] = caretGone ? null : (carried, caretColumn);
            }
            (caretLine, caretColumn) = now;
            foreach ((char name, int line, int column) in redo ? kept?.Redone ?? [] : kept?.Before ?? [])
            {
                if (line <= lastLine)
                {
                    marks[name] = (line, column);
                }
            }
        }
        foreach ((char name, (int Line, int Column)? place) in marks)
        {
            if (place is { } kept && name is >= 'A' and <= 'Z')
            {
                // An uppercase mark keeps its column, and past the text's end where its line went there.
                view.SetMarkAt(name, kept.Line, kept.Column, text);
                continue;
            }
            if (place is not { } at || at.Line > VimMotions.LastLine(text, breakEnds))
            {
                view.EraseMark(name);
                jumpMarkGone |= name == '\'';
                continue;
            }
            LineSpan span = text.GetLine(at.Line);
            view.SetMark(name, (int)Math.Min(span.Start + (long)at.Column, span.End), text);
            jumpMarkGone &= name != '\'';
        }
    }

    /// <summary>The lowercase marks Vim's undo keeps with a step put back as an undo (where they stood before it) or a redo
    /// (as its undo began) leaves them.</summary>
    private void PutBack(VimHostChange step, TextSnapshot text, IVimView view)
    {
        if (step.Step is not { } made || !StepMarks.TryGetValue(made, out KeptMarks? kept))
        {
            return;
        }
        int lastLine = VimMotions.LastLine(text, breakEnds);
        foreach ((char name, int line, int column) in step.Reason == ChangeReason.Redo ? kept.Redone ?? [] : kept.Before)
        {
            if (line <= lastLine)
            {
                LineSpan span = text.GetLine(line);
                view.SetMark(name, (int)Math.Min(span.Start + (long)column, span.End), text);
            }
        }
    }

    /// <summary>What carries the marks through a step of the host's undo or redo: Vim's own entries of its change where Vim
    /// mode kept them (<see cref="UndoLines.Entries"/>), each a pass, an undo taking back the last first; else its edits.</summary>
    private static List<List<(int First, int Last, int WasFirst, int WasLast)>> Passes(VimHostChange step, bool redo) =>
        step.Step is { } made && StepLines.TryGetValue(made, out UndoLines? kept) && kept.Entries is { } entries
            ? redo ? [.. entries.Select(entry => new List<(int, int, int, int)> { entry })]
                : [.. entries.Reverse().Select(entry => new List<(int, int, int, int)> { (entry.WasFirst, entry.WasLast, entry.First, entry.Last) })]
            : [[.. EditLines(step, step.After, belowAnyLine: true)]];

    /// <summary>Where a line stands after <paramref name="passes"/> in turn (<see cref="LineAfter"/>), gone where any took it.</summary>
    private static (int Line, bool Gone) Carried(List<List<(int First, int Last, int WasFirst, int WasLast)>> passes, int line)
    {
        bool gone = false;
        foreach (List<(int First, int Last, int WasFirst, int WasLast)> pass in passes)
        {
            (line, bool taken) = LineAfter(pass, line);
            gone |= taken;
        }
        return (line, gone);
    }

    /// <summary>Where a line of a change's text before it stands after it (<paramref name="lines"/>, <see cref="EditLines"/>):
    /// carried past the edits before it, on its place in an edit keeping as many lines; or gone, in an edit putting a
    /// different number of lines in place of its own, at that place's first line.</summary>
    private static (int Line, bool Gone) LineAfter(List<(int First, int Last, int WasFirst, int WasLast)> lines, int line)
    {
        int shift = 0;
        foreach ((int first, int last, int wasFirst, int wasLast) in lines)
        {
            if (line < wasFirst)
            {
                break;
            }
            if (line <= wasLast)
            {
                return last - first == wasLast - wasFirst ? (first + line - wasFirst, false) : (first, true);
            }
            shift = last - wasLast;
        }
        return (line + shift, false);
    }

    /// <summary>The lines Vim's undo keeps for a change, from <see cref="First"/> to <see cref="Last"/> of the text before
    /// it (none where Last is First - 1): what its undo puts back and its redo makes again in their place; and, where Vim
    /// keeps the change as several entries of undo, how many lines past those its undo and its redo leave ] and where
    /// they leave . (<see cref="UndoDot"/>).</summary>
    private sealed record UndoLines(int First, int Last)
    {
        /// <summary>Vim's entries of the change in the order it made them, each the lines it put in place of others as the
        /// text then stood, as <see cref="EditLines"/> gives them, which carry the marks through its undo and redo; null
        /// where the host's edits carry them as Vim's entries do.</summary>
        public IReadOnlyList<(int First, int Last, int WasFirst, int WasLast)>? Entries { get; init; }

        public int UndoPast { get; init; }

        public UndoDot UndoDot { get; init; }

        public int RedoPast { get; init; }

        public UndoDot RedoDot { get; init; }
    }

    /// <summary>Where Vim's undo or redo of a change leaves .: on the first line it puts back or makes again, the line after
    /// it, or the line it leaves ] on before the text's end bounds ] (past that end, nowhere).</summary>
    private enum UndoDot
    {
        First,
        Next,
        Last,
    }

    /// <summary>The lines Vim's undo keeps for the last command's change, and the lowercase marks as they stood before it
    /// (<see cref="namedMarks"/>), kept by the step of undo it made, where it made one of its own; never by a step an undo or
    /// redo (<paramref name="heard"/>) went to.</summary>
    private void KeepUndoLines(IVimView view, IReadOnlyList<VimHostChange> heard)
    {
        if (view.UndoStep is { } step && !ReferenceEquals(step, stepBefore))
        {
            if (undoLines is { } lines)
            {
                StepLines.AddOrUpdate(step, lines);
            }
            if (undoCursor is { } cursor)
            {
                StepCursors.AddOrUpdate(step, cursor);
            }
            if (!heard.Any(change => change.Reason is ChangeReason.Undo or ChangeReason.Redo) && !StepMarks.TryGetValue(step, out _))
            {
                StepMarks.AddOrUpdate(step, new KeptMarks([.. namedMarks]));
            }
        }
        undoLines = null;
    }

    /// <summary>Where Vim's undo and redo of a change leave the cursor: on <see cref="Line"/>, at <see cref="Column"/> (no
    /// further than the line's last character); at the last line's first non-blank where the text ends above Line. Where
    /// Vim keeps the change as two entries of undo, <see cref="Undone"/> and <see cref="Redone"/> say when it goes elsewhere.</summary>
    private sealed record UndoCursor(int Line, int Column)
    {
        public EntriesCursor? Undone { get; init; }

        public EntriesCursor? Redone { get; init; }
    }

    /// <summary>Where Vim's undo or redo of a change it keeps as two entries leaves the cursor: where the change began while
    /// that line lies between <see cref="One"/>'s or <see cref="Two"/>'s ends (each entry's lines, from the line above
    /// what it took or put to the line below), else at <see cref="Target"/>'s first non-blank, the last line's past the end.</summary>
    private sealed record EntriesCursor(int Target, (int First, int Last) One, (int First, int Last) Two)
    {
        public bool Holds(int line) => (line >= One.First && line <= One.Last) || (line >= Two.First && line <= Two.Last);
    }

    /// <summary>A command begins at the carets <paramref name="selections"/>: where its change's undo leaves the cursor is
    /// told afresh.</summary>
    private void BeginChange(TextSnapshot text, SelectionSet selections)
    {
        undoCursor = null;
        commandCaret = selections.HasMultiple ? null : CursorOf(text, selections.Primary.Caret);
    }

    private static UndoCursor CursorOf(TextSnapshot text, int offset)
    {
        int line = text.GetLineFromOffset(offset);
        return new UndoCursor(line, offset - text.GetLineStart(line));
    }

    /// <summary>Where the command under way landed [, as where its change's undo leaves the cursor; null with none landed
    /// or several carets.</summary>
    private UndoCursor? Begun() =>
        commandCaret is not null && landing.FindIndex(mark => mark.Name == '[') is int at and >= 0 ? new UndoCursor(landing[at].Line, landing[at].Column) : null;

    /// <summary>The host's undo or redo is about to run on <paramref name="text"/> while Vim mode stands in normal mode: the
    /// marks the last command sets landed, and what Vim's undo keeps of the step its change made (its lines, its marks,
    /// where its cursor goes) kept by that step, as the next key would.</summary>
    public void Undoing(TextSnapshot text, SelectionSet selections, IVimView view)
    {
        breakEnds = view.KeepsFinalLineBreak;
        LandJump(text, selections, view);
        if (replaying)
        {
            return;
        }
        LandMarks(text, view);
        KeepUndoLines(view, []);
    }

    /// <summary>Where Vim's undo or redo leaves the cursor once the host's undo or redo made <paramref name="change"/> of
    /// <paramref name="text"/>: as the step's change began (<see cref="UndoCursor"/>), but on the first line the change put
    /// where that line lies apart from those lines (a line or more between), or as the change's two entries say
    /// (<see cref="EntriesCursor"/>), at the column the caret aimed at as it began, as Neovim's 'nostartofline' keeps it;
    /// null where Vim mode made no such step, the host's own carets standing.</summary>
    public int? UndoneCaret(VimHostChange change, TextSnapshot text, IVimView view)
    {
        if (change.Step is not { } step || !StepCursors.TryGetValue(step, out UndoCursor? cursor))
        {
            return null;
        }
        bool ends = view.KeepsFinalLineBreak;
        int last = VimMotions.LastLine(text, ends);
        if ((change.Reason == ChangeReason.Redo ? cursor.Redone : cursor.Undone) is { } entries)
        {
            if (!entries.Holds(cursor.Line))
            {
                return Aimed(Math.Clamp(entries.Target, 0, last));
            }
        }
        else
        {
            (int first, int put) = (cursor.Line, cursor.Line);
            if (change.Edits.Count > 0)
            {
                (first, put) = (int.MaxValue, int.MinValue);
                foreach ((int from, int to, int _, int _) in EditLines(change, text, belowAnyLine: true))
                {
                    (first, put) = (Math.Min(first, from), Math.Max(put, to));
                }
            }
            first = Math.Clamp(first, 0, last);
            if (cursor.Line < first - 1 || cursor.Line > Math.Max(put, first - 1) + 1)
            {
                return Aimed(first);
            }
        }
        if (cursor.Line > last)
        {
            return Aimed(last);
        }
        LineSpan line = text.GetLine(cursor.Line);
        return Settled(text, (int)Math.Min(line.Start + (long)cursor.Column, line.End), ends);

        // The column the caret aimed at as u or CTRL-R was pressed, j and k's where they aimed it.
        int Aimed(int number)
        {
            int tab = view.Indent.TabWidth;
            int aim = runAims is ({ Count: 1 } carets, [int aimed]) && carets.Primary.Caret == change.CaretBefore ? aimed
                : AimFrom(change.Before, Math.Min(change.CaretBefore, change.Before.Length), tab);
            return AtColumn(text, number, aim, tab, ends);
        }
    }

    /// <summary>[ ] and . after the last of the host's undos or redos (<paramref name="steps"/>), as Vim's after its own: [ and
    /// . at the first line it put back or made again, [ at the line above where that was whole lines at the text's end, ]
    /// at its last; each at its line's start, . taken away past the text's end; the marks by every step (<see cref="FollowMarks"/>).
    /// Where Vim mode made the step, the lines Vim's undo keeps for it (<see cref="StepLines"/>); else what its edits put
    /// back or made (<see cref="UndoneLines"/>), a step of nothing's the caret's line.</summary>
    private void Undone(IReadOnlyList<VimHostChange> steps, TextSnapshot text, int caret, IVimView view)
    {
        layoutAsked = false;
        FollowMarks(steps, text, caret, view);
        VimHostChange change = steps[^1];
        int caretLine = text.GetLineFromOffset(caret);
        bool redo = change.Reason == ChangeReason.Redo;
        (int before, int after) = (VimMotions.LastLine(change.Before, breakEnds), VimMotions.LastLine(text, breakEnds));
        int more = after - before;
        UndoLines? kept = change.Step is { } step && StepLines.TryGetValue(step, out UndoLines? found) ? found : null;
        (int first, int last, int wasFirst, int wasLast) = kept is not null
            ? redo ? (kept.First, kept.Last + more, kept.First, kept.Last) : (kept.First, kept.Last, kept.First, kept.Last - more)
            : change.Edits.Count > 0 ? UndoneLines(change, text)
            : (caretLine, caretLine, caretLine, caretLine);
        // Whole lines taken from or put at the text's end mark the line above them too.
        bool atEnd = last < first ? first > after : wasLast < wasFirst && last >= after && wasFirst > before;
        int top = Math.Clamp(atEnd ? first - 1 : first, 0, after);
        // Where Vim keeps the change as several entries, ] goes past the lines kept and . where the last entry it took leaves it.
        last += kept is null ? 0 : redo ? kept.RedoPast : kept.UndoPast;
        int dot = (kept is null ? UndoDot.First : redo ? kept.RedoDot : kept.UndoDot) switch
        {
            UndoDot.Next => first + 1,
            UndoDot.Last => Math.Max(first, last),
            _ => first,
        };
        view.SetMark('[', text.GetLineStart(top), text);
        view.SetMark(']', text.GetLineStart(Math.Clamp(Math.Max(first, last), top, after)), text);
        if (dot > after)
        {
            view.EraseMark('.');
        }
        else
        {
            view.SetMark('.', text.GetLineStart(dot), text);
        }
    }

    /// <summary>What Vim says of the host's undo or redo, as its own says it: how many lines came or went, else how many
    /// lines the change spans (those Vim's undo keeps, <see cref="StepLines"/>, one for a step of nothing), the step's
    /// number (<paramref name="number"/>), and when it was made, under 100 seconds ago in seconds, else its time (and an
    /// earlier day's date).</summary>
    public Words Undid(VimHostChange change, long number, TimeSpan ago, DateTime at)
    {
        int more = VimMotions.LastLine(change.After, breakEnds) - VimMotions.LastLine(change.Before, breakEnds);
        int spans = change.Step is { } step && StepLines.TryGetValue(step, out UndoLines? kept) ? kept.Last - kept.First + 1
            : change.Edits.Count > 0 ? UndoneLines(change, change.After) is var (first, last, _, _) ? last - first + 1 : 1
            : 1;
        Words what = more > 0 ? VimWords.MoreLines(more) : more < 0 ? VimWords.FewerLines(-more) : VimWords.LinesChanged(Math.Max(1, spans));
        Words when = ago.TotalSeconds < 100 ? VimWords.SecondsAgo(Math.Floor(ago.TotalSeconds))
            : at.Date == DateTime.Today ? VimWords.ChangedAt(at) : VimWords.ChangedOn(at, at);
        Words numbered = Words.Verbatim(number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return change.Reason == ChangeReason.Redo ? VimWords.RedoneAfter(what, numbered, when) : VimWords.UndoneBefore(what, numbered, when);
    }

    /// <summary>The lines a change's edits made in its text, <paramref name="text"/>, from the first to the last, and the
    /// lines they were in the text before, each edit's whole lines where it takes or puts lines from a line's start, or
    /// lines at the text's end after the line it begins at the end of, else the lines its two ends stand on.</summary>
    private static (int First, int Last, int WasFirst, int WasLast) UndoneLines(VimHostChange change, TextSnapshot text)
    {
        (int First, int Last, int WasFirst, int WasLast) all = (int.MaxValue, int.MinValue, int.MaxValue, int.MinValue);
        foreach ((int first, int last, int wasFirst, int wasLast) in EditLines(change, text))
        {
            all = (Math.Min(all.First, first), Math.Max(all.Last, last), Math.Min(all.WasFirst, wasFirst), Math.Max(all.WasLast, wasLast));
        }
        return all;
    }

    /// <summary>Each edit's lines in <see cref="UndoneLines"/>' terms: those it made in the change's text and those it put
    /// them in place of in the text before; lines taken or put after any line's end below it where
    /// <paramref name="belowAnyLine"/> says so, as Vim's marks take them, else only at the text's end.</summary>
    private static IEnumerable<(int First, int Last, int WasFirst, int WasLast)> EditLines(VimHostChange change, TextSnapshot text, bool belowAnyLine = false)
    {
        TextSnapshot before = change.Before;
        int shift = 0;
        foreach (TextEdit edit in change.Edits)
        {
            int at = edit.Start + shift;
            shift += edit.Text.Length - edit.Length;
            yield return Lines(edit, at);
        }

        (int, int, int, int) Lines(TextEdit edit, int at)
        {
            string taken = before.GetText(edit.Start, edit.Length);
            int end = at + edit.Text.Length;
            int was = before.GetLineFromOffset(edit.Start);
            int line = text.GetLineFromOffset(at);
            if (edit.Start == before.GetLineStart(was) && EndsLine(taken) && EndsLine(edit.Text))
            {
                return (line, line + Breaks(edit.Text) - 1, was, was + Breaks(taken) - 1);
            }
            if ((belowAnyLine ? edit.End == before.GetLine(before.GetLineFromOffset(edit.End)).End && end == text.GetLine(text.GetLineFromOffset(end)).End
                    : edit.End == before.Length && end == text.Length) && edit.Start == before.GetLine(was).End && StartsLine(taken) && StartsLine(edit.Text))
            {
                return (line + 1, line + Breaks(edit.Text), was + 1, was + Breaks(taken));
            }
            return (line, text.GetLineFromOffset(end), was, before.GetLineFromOffset(edit.End));
        }

        static bool EndsLine(string part) => part.Length == 0 || part[^1] == '\n';

        static bool StartsLine(string part) => part.Length == 0 || part[0] is '\n' or '\r';

        static int Breaks(string part) => part.Count(c => c == '\n');
    }

    /// <summary>The host laid out the lines = asked for (<paramref name="request"/>) as the step of undo <paramref name="step"/>,
    /// which keeps those lines for its undo and redo whatever the layout changed.</summary>
    public void LaidOut(VimRequest request, object? step)
    {
        if (step is not null && LayoutLines.TryGetValue(request, out UndoLines? lines))
        {
            StepLines.AddOrUpdate(step, lines);
            LayoutLines.Remove(request);
        }
        if (step is not null && LayoutCursors.TryGetValue(request, out UndoCursor? cursor))
        {
            StepCursors.AddOrUpdate(step, cursor);
            LayoutCursors.Remove(request);
        }
    }

    /// <summary>The layout = asked for in <paramref name="result"/> undone to <paramref name="from"/>, where its stretch began.</summary>
    private void LaysOutFrom(VimResult result, TextSnapshot text, int from)
    {
        if (result.Request is { Kind: VimRequestKind.Reformat } layout && commandCaret is not null)
        {
            LayoutCursors.AddOrUpdate(layout, CursorOf(text, from));
        }
    }

    /// <summary>. after the lines = asked laid out, as Vim's: at the start of the first line the layout changed, where the
    /// host's change after the request is that layout.</summary>
    private void LaidOut(VimHostChange change, TextSnapshot text, IVimView view)
    {
        if (!layoutAsked)
        {
            return;
        }
        layoutAsked = false;
        TextEdit first = change.Edits[0];
        int line = text.GetLineFromOffset(first.Start);
        LineSpan now = text.GetLine(line);
        LineSpan was = change.Before.GetLine(change.Before.GetLineFromOffset(first.Start));
        // A layout's first edit may begin at the end of a line it leaves as it was.
        if (now.Length == was.Length && text.GetText(now.Start, now.Length) == change.Before.GetText(was.Start, was.Length) && line < VimMotions.LastLine(text, breakEnds))
        {
            line++;
        }
        view.SetMark('.', text.GetLineStart(line), text);
    }

    /// <summary>The blanks of each line a caret ends on at its end, where the line holds nothing else; null with none.</summary>
    private static EditPlan? Unindented(TextSnapshot text, SelectionSet carets)
    {
        List<TextEdit> edits = [];
        foreach (Selection caret in carets.Items)
        {
            LineSpan line = VimMotions.LineOf(text, caret.Caret);
            if (line.Length > 0 && caret.Caret == line.End && TextNavigation.IndentEnd(text, line) == line.End && (edits.Count == 0 || edits[^1].Start != line.Start))
            {
                edits.Add(new TextEdit(line.Start, line.Length, string.Empty));
            }
        }
        return edits.Count == 0 ? null : new EditPlan(edits, TextEditing.MapThrough(carets, edits), EditKind.Joined);
    }

    /// <summary>The blanks of each line one of <paramref name="leaving"/> stands at the end of, where the line holds nothing
    /// else, taken out as the carets move to <paramref name="to"/>, where the plan leaves them; null with none.</summary>
    private static EditPlan? Unindented(TextSnapshot text, SelectionSet? leaving, SelectionSet to) =>
        leaving is not null && Unindented(text, leaving) is { } plan ? plan with { Selections = TextEditing.MapThrough(to, plan.Edits) } : null;

    /// <summary>The session's line breaks (<see cref="lineBreaks"/>) as places in what it typed, read from the text at
    /// <paramref name="first"/>; null where the text no longer holds a break at each, in order.</summary>
    private List<(int At, string Indent)>? BreaksIn(TextSnapshot text, int first, string typed)
    {
        if (lineBreaks is not { Count: > 0 } kept)
        {
            return null;
        }
        List<(int At, string Indent)> found = [];
        foreach ((int at, string indent) in kept)
        {
            // What was typed reads each "\r\n" as one "\n".
            int crlf = at > first ? text.GetText(first, at - first).Split("\r\n").Length - 1 : 0;
            int place = at - first - crlf;
            if (place < 0 || place >= typed.Length || typed[place] != '\n' || found.Count > 0 && found[^1].At >= place)
            {
                return null;
            }
            found.Add((place, indent));
        }
        return found;
    }

    /// <summary>What a session typed with the indent each of its line breaks wrote taken out, and where those breaks stand in
    /// it; null where one's indent is no longer as written (typed over, taken back by hand), which . then types as it stands.
    /// An indent the session's end took from a blank last line is taken out with it.</summary>
    private static (string Text, int[] Breaks)? WithoutIndents(string typed, List<(int At, string Indent)> breaks)
    {
        System.Text.StringBuilder made = new(typed.Length);
        List<int> places = [];
        int from = 0;
        foreach ((int at, string indent) in breaks)
        {
            made.Append(typed, from, at - from);
            places.Add(made.Length);
            made.Append('\n');
            from = at + 1;
            int lineEnd = typed.IndexOf('\n', from) is int next and >= 0 ? next : typed.Length;
            if (typed.AsSpan(from).StartsWith(indent, StringComparison.Ordinal))
            {
                from += indent.Length;
            }
            else if (lineEnd == typed.Length && typed.AsSpan(from).Trim(" \t").IsEmpty && indent.StartsWith(typed[from..], StringComparison.Ordinal))
            {
                from = typed.Length;
            }
            else
            {
                return null;
            }
        }
        made.Append(typed, from, typed.Length - from);
        return (made.ToString(), [.. places]);
    }

    /// <summary>Whether what was typed ends with a line break and blanks alone after it.</summary>
    private static bool BlankAfterBreak(string typed)
    {
        int end = typed.LastIndexOf('\n');
        return end >= 0 && typed.AsSpan(end + 1).Trim(" \t").IsEmpty;
    }

    private static string TrimLastIndent(string typed)
    {
        int end = typed.Length;
        while (end > 0 && typed[end - 1] is ' ' or '\t')
        {
            end--;
        }
        return end == 0 || typed[end - 1] == '\n' ? typed[..end] : typed;
    }

    /// <summary>. : the last change again, with the count given in place of its own, as one step of undo.</summary>
    private VimResult Again(int count, TextSnapshot text, SelectionSet selections, IVimView view)
    {
        if (lastChange is not { } change)
        {
            return VimResult.Held;
        }
        List<string> keys = [.. change.Keys];
        if (keys.Count >= 2 && keys[0] == "\"" && keys[1] is [>= '1' and <= '8'] digit)
        {
            // A put from a numbered register puts the next one up each time it is repeated.
            keys[1] = ((char)(digit[0] + 1)).ToString();
            lastChange = change with { Keys = keys };
        }
        int times = count > 0 ? count : change.Count;
        ChangeMade kept = lastChange!;
        if (count > 0 && change.Visual is null)
        {
            // A count given replaces the change's own for each . after it too, where the change is made.
            lastChange = kept with { Count = count };
        }
        List<EditPlan> plans = [];
        SelectionSet carets = selections;
        VimRequest? asked = null;
        IReadOnlyList<string>? pressedAfter = null;
        replaying = true;
        replayingCounted = count > 0;
        try
        {
            if (change.Visual is { Again: not InsertAgain.None } again)
            {
                // I or A over characters or lines types again from the carets, taking no stretch.
                Follow(InsertedAgain(text, carets, again, new Command(keys, 0, null, null, "visual", null), view));
                keys = [];
                times = 0;
            }
            else if (change.Visual is { } extent)
            {
                // A visual change takes as much again from each caret, its count its own, which a block's, a shift and CTRL-A or CTRL-X go on by.
                times = extent.Mode == VimMode.VisualBlock || keys.Contains(">") || keys.Contains("<") || keys.Contains(VimKeys.CtrlA) || keys.Contains(VimKeys.CtrlX) ? change.Count : 0;
                Mode = extent.Mode;
                IReadOnlyList<Selection> from = extent.Mode == VimMode.VisualBlock ? [carets.Primary] : carets.Items;
                regions = [.. from.Select(c => FromExtent(text, c.Caret, extent, view))];
                visualPrimary = extent.Mode == VimMode.VisualBlock ? 0 : carets.PrimaryIndex;
                visualAims = [.. regions.Select(_ => -1)];
                againAtEnd = extent.ToEnd;
                againAims = [.. from.Select(c => AimOf(text, c.Caret, view.Indent.TabWidth))];
                carets = ShowVisual(text, view).Selections!;
            }
            List<string> typed = times > 0 ? [.. times.ToString(System.Globalization.CultureInfo.InvariantCulture).Select(c => c.ToString())] : [];
            actedOnNothing = false;
            foreach (string key in typed.Concat(keys))
            {
                Follow(Press(key, text, carets, view));
            }
            // A change that fails keeps its own count; one whose operator finds nothing to change is made all the same.
            if (plans.Count == 0 && !actedOnNothing && Mode == VimMode.Normal && change.Visual is null)
            {
                // A change failing again keeps its count, and what it typed is pressed as normal mode's keys, as Vim's are.
                lastChange = kept with { JoinedNothing = lastChange?.JoinedNothing ?? kept.JoinedNothing };
                pressedAfter = change.Inserted.Length > 0 ? [.. VimKeys.Pressed(change.Inserted), VimKeys.Escape] : null;
            }
            if (Mode == VimMode.Replace)
            {
                foreach (string over in VimKeys.Pressed(change.Inserted))
                {
                    Follow(Press(over, text, carets, view));
                }
                Follow(Press(VimKeys.Escape, text, carets, view));
            }
            if (Mode == VimMode.Insert)
            {
                foreach (string deleting in change.Before)
                {
                    // What the insert deleted past where it began, deleted again as it was: a 0 or ^ typed for the CTRL-D after it.
                    if (VimKeys.IsTyped(deleting))
                    {
                        Type(deleting);
                        lastTyped = deleting;
                        continue;
                    }
                    if (deleting == VimKeys.Backspace)
                    {
                        // Backspace as the editor's takes it, the session following it as it followed the editor's.
                        if (TextEditing.Backspace(text, carets, view.Indent) is { } back)
                        {
                            backspacedAt = carets.Primary.Caret;
                            FollowBackspace(back.Edits);
                            Follow(new VimResult(true, Edits: [back with { Kind = EditKind.Joined }]));
                        }
                        continue;
                    }
                    Follow(Press(deleting, text, carets, view));
                }
                foreach (InsertStep step in change.Steps)
                {
                    // What it typed before each register's lines it put above its line, then the lines put again.
                    TypedWithBreaks(step.Typed, step.Breaks);
                    if (StepPut(step, text, carets, view) is { } lines)
                    {
                        Follow(new VimResult(true, Edits: [lines]));
                    }
                }
                TypedWithBreaks(change.Inserted, change.Breaks);
                Follow(LeaveInsert(text, carets, view));
            }
        }
        finally
        {
            replaying = false;
            replayingCounted = false;
            blockAgain = null;
            againAims = [];
            pending.Clear();
        }
        if (change.Visual is { Mode: VimMode.VisualLine, Again: InsertAgain.None } && change.Keys.Count > 0 && change.Keys[^1] is "u" or "U" or "~")
        {
            // A change of case over lines made again leaves the carets where it began, as Vim's does.
            carets = selections;
        }
        if (plans.Count == 0 && asked is null && pressedAfter is null && carets.SameAs(selections) && change.Visual is null)
        {
            // A change made again that does nothing (CTRL-A finding no number) leaves j and k's column as it was, one of visual mode setting it afresh.
            return VimResult.Held;
        }
        if (plans.Count == 0)
        {
            return new VimResult(true, carets) { Request = asked, Replay = pressedAfter, Played = pressedAfter?.Count ?? 0 };
        }
        plans[^1] = plans[^1] with { Selections = carets };
        return new VimResult(true, Edits: [.. plans.Select(p => p with { Kind = EditKind.Joined })]) { Request = asked };

        void Type(string typed)
        {
            if (typed.Length > 0)
            {
                Follow(new VimResult(true, Edits: [TextEditing.Insert(text, carets, LineEndings.In(typed, view.LineEnding), EditKind.Joined)]));
            }
        }

        // Each line break Enter made is made again as Enter makes it here, its blanks taken and its indent this line's.
        void TypedWithBreaks(string inserted, IReadOnlyList<int> breaks)
        {
            int from = 0;
            foreach (int at in breaks)
            {
                Type(inserted[from..at]);
                Follow(new VimResult(true, Edits: [TypedBreak(text, carets, view)]));
                from = at + 1;
            }
            Type(inserted[from..]);
        }

        void Follow(VimResult result)
        {
            asked ??= result.Request;
            foreach (EditPlan plan in result.Edits ?? [])
            {
                plans.Add(plan);
                text = text.Apply(plan.Edits);
                carets = plan.Selections;
            }
            if (result.Selections is { } moved)
            {
                carets = moved;
            }
        }
    }
}
