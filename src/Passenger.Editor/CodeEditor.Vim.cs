using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Passenger.Core;
using Avalonia.Media;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Vim mode in the editor: keys through <see cref="Vim"/> before any keymap, carets standing on a character in
/// normal mode however they were put there, the input method off in normal mode so each key reaches it as a command but
/// composing on its command line, and what insert mode types one step of undo.</summary>
public sealed partial class CodeEditor
{
    private Vim? vim;

    /// <summary>Set while the editor does what Vim asked, so the selections it sets are Vim's own.</summary>
    private bool followingVim;


    private VimRegisters vimRegisters = new();

    /// <summary>The wait for more keys toward a mapping (timeoutlen), and the length it waits.</summary>
    private (Debounce Wait, int Length)? vimTimeout;

    private EditorVimView? vimView;

    private IVimView VimView => vimView ??= new EditorVimView(this);

    /// <summary>Whether keys go through Vim's modes first (<see cref="PressVim"/>); turned off, the editor is modeless again.</summary>
    public bool UsesVim
    {
        get => vim is not null;
        set
        {
            if (UsesVim != value)
            {
                vim = value ? new Vim(vimRegisters) : null;
                vimPlayedOpen = null;
                FollowVimTimeout();
                FollowVimMode();
                SetSelections(selections, reveal: false);
            }
        }
    }

    /// <summary>The registers Vim mode yanks into and puts from: the editor's own until its host gives the set its editors
    /// share (a window's), so what one editor yanks another of the same host puts.</summary>
    public VimRegisters VimRegisters
    {
        get => vimRegisters;
        set
        {
            vimRegisters = value;
            if (vim is not null)
            {
                vim.Registers = value;
            }
        }
    }

    /// <summary>The keys of <see cref="Vim.CtrlKeys"/> left to the keymap rather than taken by Vim mode, by Vim's names.</summary>
    public IReadOnlySet<string> VimLeavesKeys { get; set; } = new HashSet<string>();

    /// <summary>The width Vim's gq wraps at where textwidth is not set (the file's max_line_length); 0 for none.</summary>
    public int LineLength { get; set; }

    /// <summary>Vim's mode now, or null with Vim mode off: for the status bar.</summary>
    public VimMode? VimModeShown => vim?.Mode;

    /// <summary>Where visual mode's main cursor stands while it shows its selections, which end past it (a linewise one at
    /// the next line's start): for the status bar's place; null outside visual mode.</summary>
    public TextPosition? VimCursorPosition => vim?.VisualCursor(selections) is int cursor ? document.Snapshot.GetPosition(cursor) : null;

    /// <summary>The keys of a Vim command typed so far ("2d"), and the register q records into, empty with none or Vim
    /// mode off.</summary>
    public string VimPending => vim is null ? string.Empty : vim.Recording is { } register ? $"{vim.Pending} recording @{register}".TrimStart() : vim.Pending;

    /// <summary>Vim's mode, its half-typed command or its command line changed.</summary>
    public event EventHandler? VimModeChanged;

    /// <summary>The command line Vim mode has open (":s/a/b", "/foo") for the host's status bar, what an input method is
    /// composing on it after what is typed; null with none.</summary>
    public string? VimCommandLine => vim?.CommandLine is { } line ? line + Composition : null;

    /// <summary>Where the host shows the end of Vim mode's command line, in the editor's own coordinates, for the input
    /// method's window while the line takes its text; null opens it at the caret.</summary>
    public Func<Rect?>? VimCommandLineEnd { get; set; }

    /// <summary>Vim mode has words for the host's status bar: a search's wrap or failure, an ex command's answer.</summary>
    public event EventHandler<VimMessage>? VimSaid;

    /// <summary>Vim mode asks what only the host can do: save, close or open a file, or step through its places.</summary>
    public event EventHandler<VimRequest>? VimAsked;

    /// <summary>A Vim jump left a place (the offset given), for the host's history of places.</summary>
    public event EventHandler<int>? VimJumped;

    /// <summary>A key through Vim mode before any keymap: true when Vim took it, with <paramref name="action"/> (one of
    /// <see cref="EditorActions"/>) for the host to run <paramref name="repeat"/> times as its keymap would, so undo stays
    /// the window's. A modifier pressed alone, every key while an input method composes, and on the command line, in
    /// replace mode and for a command waiting for its character a key the input method took or one that types (its text,
    /// a dead key's composed with the next, comes as text input) are left to the keymap.</summary>
    public bool PressVim(KeyEventArgs e, out string? action, out int repeat)
    {
        action = null;
        repeat = 0;
        if (vim is null || KeymapDispatcher.IsModifierOnly(e.Key) || Composition.Length > 0
            || (vim is { CommandLine: not null } or { Mode: VimMode.Replace } or { AwaitsCharacter: true } && (e.Key == Key.ImeProcessed || Types(e))))
        {
            // A modifier pressed on its own comes before the key it changes, so it must not end a count or operator.
            return false;
        }
        string key = VimKey(e);
        if (VimLeavesKeys.Contains(key))
        {
            return false;
        }
        VimMode was = vim.Mode;
        string pendingWas = VimPending;
        string? lineWas = vim.CommandLine;
        VimResult result = vim.Press(key, document.Snapshot, selections, VimView);
        FollowVim(result, was);
        action = result.Action;
        repeat = action is null ? 0 : result.Repeat;
        if (vim?.Mode == was && (VimPending != pendingWas || vim.CommandLine != lineWas))
        {
            VimModeChanged?.Invoke(this, EventArgs.Empty);
        }
        if (vim?.CommandLine is not null)
        {
            // The input method's window follows the command line's end, which the host moved as it showed the line.
            FollowInputMethod();
        }
        FollowVimTimeout();
        return result.Taken;
    }

    /// <summary>Keys held toward a mapping wait timeoutlen for more, begun again at each key, then mean themselves; with
    /// timeout off, or none held, nothing waits.</summary>
    private void FollowVimTimeout()
    {
        VimOptions options = vimRegisters.Options;
        if (vim is not { AwaitsMapping: true } || !options.Timeout)
        {
            vimTimeout?.Wait.Stop();
            return;
        }
        if (vimTimeout is not { } timeout || timeout.Length != options.TimeoutLength)
        {
            vimTimeout?.Wait.Stop();
            timeout = (new Debounce(TimeSpan.FromMilliseconds(options.TimeoutLength), VimTimedOutAsync), options.TimeoutLength);
            vimTimeout = timeout;
        }
        timeout.Wait.Restart();
    }

    /// <summary>timeoutlen passed with keys held toward a mapping: they are pressed as what they come to.</summary>
    private Task VimTimedOutAsync()
    {
        if (vim is { AwaitsMapping: true } held)
        {
            FollowVim(held.TimedOut(), held.Mode);
            VimModeChanged?.Invoke(this, EventArgs.Empty);
            FollowVimTimeout();
        }
        return Task.CompletedTask;
    }

    /// <summary>A command line run as if typed after ':' (one of :bufdo's, in the file shown), what it does done (an undo
    /// or redo by the editor's own) and asked of the host; the words it said, null for none or with Vim mode off.</summary>
    public VimMessage? RunVimCommand(string line)
    {
        if (vim is null)
        {
            return null;
        }
        VimResult result = vim.RunCommand(line, document.Snapshot, selections, VimView);
        FollowVim(result, vim.Mode);
        for (int r = 0; result.Action is { } action && r < result.Repeat; r++)
        {
            TryExecute(action);
        }
        return result.Message is { } said ? new VimMessage(said, result.MessageIsError) : null;
    }

    /// <summary>Text typed on Vim's command line: a key's, an input method's committed text, a dead key's character. A
    /// stretch at its end the input method chose (press and hold's letter) is typed over.</summary>
    private void TypeOnVimCommandLine(string typed)
    {
        inputMethod?.Committed();
        int over = inputMethod?.TakeCommandLineChoice() ?? -1;
        while (over >= 0 && vim?.CommandLine is { } line && line.Length - 1 > over)
        {
            FollowVim(vim.Press(VimKeys.Backspace, document.Snapshot, selections, VimView), vim.Mode);
        }
        foreach (System.Text.Rune rune in typed.EnumerateRunes())
        {
            if (vim?.CommandLine is null)
            {
                break;
            }
            FollowVim(vim.Press(rune.ToString(), document.Snapshot, selections, VimView), vim.Mode);
        }
        VimModeChanged?.Invoke(this, EventArgs.Empty);
        FollowInputMethod();
    }

    /// <summary>Text replace mode types over: a key's, an input method's committed text, a dead key's character. A stretch
    /// the input method chose before the caret (press and hold's letter) is taken back first, as Backspace takes it.</summary>
    private void TypeOverInReplaceMode(string typed)
    {
        inputMethod?.Committed();
        if (selections.Primary.Length > 0 && vim is { Mode: VimMode.Replace } held)
        {
            int chosen = document.Snapshot.GetText(selections.Primary.Start, selections.Primary.Length).EnumerateRunes().Count();
            SetSelections(selections.With(s => Selection.At(s.End)), reveal: false);
            for (int i = 0; i < chosen; i++)
            {
                FollowVim(held.Press(VimKeys.Backspace, document.Snapshot, selections, VimView), VimMode.Replace);
            }
        }
        foreach (System.Text.Rune rune in typed.EnumerateRunes())
        {
            if (vim is not { Mode: VimMode.Replace } replacing)
            {
                break;
            }
            FollowVim(replacing.Press(rune.ToString(), document.Snapshot, selections, VimView), VimMode.Replace);
        }
        VimModeChanged?.Invoke(this, EventArgs.Empty);
        FollowVimTimeout();
    }

    /// <summary>Text given to a command waiting for its character (r, f, m, a register's name): a key's, an input method's
    /// committed text, a dead key's character, each character pressed while one is waited for.</summary>
    private void TypeToVimCommand(string typed)
    {
        inputMethod?.Committed();
        foreach (System.Text.Rune rune in typed.EnumerateRunes())
        {
            if (vim is not { AwaitsCharacter: true } waiting)
            {
                break;
            }
            VimMode was = waiting.Mode;
            FollowVim(waiting.Press(rune.ToString(), document.Snapshot, selections, VimView), was);
        }
        VimModeChanged?.Invoke(this, EventArgs.Empty);
        FollowVimTimeout();
    }

    /// <summary>The host laid out the lines Vim's = asked for (<paramref name="request"/>) as the step of undo
    /// <paramref name="step"/>, whatever keys came while it worked.</summary>
    public void FollowVimLayout(VimRequest request, object? step) => vim?.LaidOut(request, step);

    /// <summary>Leaves insert mode as Escape does, where something else heard the Escape first (the code's choices it
    /// closed); false with Vim mode off or already in normal mode.</summary>
    public bool EndVimInsert()
    {
        if (vim is not { Mode: VimMode.Insert } || Composition.Length > 0)
        {
            return false;
        }
        FollowVim(vim.Press(VimKeys.Escape, document.Snapshot, selections, VimView), VimMode.Insert);
        return true;
    }

    /// <summary>What Vim made of a key, done: entering insert mode first so the edit that begins it joins its step of
    /// undo, leaving it last so the edits that end it do too; several edits of normal mode one step; the clipboard written
    /// or read for + and *.</summary>
    private void FollowVim(VimResult result, VimMode was)
    {
        followingVim = true;
        try
        {
            FollowVimResult(result, was);
        }
        finally
        {
            followingVim = false;
        }
        if (vim?.AwaitsMotion == true != caretAwaitsMotion)
        {
            // An operator begun or ended changes the caret's shape alone, which the overlay draws, shown at once.
            caretAwaitsMotion = !caretAwaitsMotion;
            RestartBlink();
            RedrawOverlay();
        }
    }

    /// <summary>Whether the caret was last asked drawn as an operator waiting for its motion.</summary>
    private bool caretAwaitsMotion;

    private void FollowVimResult(VimResult result, VimMode was)
    {
        if (Vim.IsVisual(was) && result.Edits is { Count: > 0 })
        {
            // Undo puts back carets at the visual stretches' starts, never the stretches themselves.
            Selections = selections.With(s => Selection.At(s.Start));
        }
        bool entering = was is not (VimMode.Insert or VimMode.Replace) && vim?.Mode is VimMode.Insert or VimMode.Replace && !result.ResumesInsert;
        if (entering)
        {
            FollowVimMode();
        }
        SelectionSet before = selections;
        IReadOnlyList<EditPlan> edits = result.Edits ?? [];
        bool oneStep = !entering && was is not (VimMode.Insert or VimMode.Replace) && edits.Count > 1;
        long place = document.UndoPlace;
        if (oneStep)
        {
            document.BreakUndoGroup();
        }
        for (int i = 0; i < edits.Count; i++)
        {
            EditPlan plan = edits[i];
            // Marks on lines a plan moves (:m) go with them, where anchors would stay where the lines were taken.
            IReadOnlyList<(char Name, int LineStart, int Column)> carried = plan.Moved.Count > 0 ? vimView?.Marks.MovedBy(plan.Moved) ?? [] : [];
            long last = document.UndoPlace;
            Apply(plan);
            vimView?.Marks.SetMoved(carried);
            if (i == 0 && result.Amends)
            {
                // The edit belongs to the step before the last break, which it joins.
                document.JoinUndoSince(last - 1);
            }
        }
        if (oneStep)
        {
            document.JoinUndoSince(place);
            document.BreakUndoGroup();
        }
        if (edits.Count == 0 && result.Selections is { } moved)
        {
            Selections = moved;
        }
        if (result.TakesStep && result.ChangesNothing)
        {
            // A change of nothing is a step of undo all the same, which typing joins where it began insert mode.
            document.Unchanged(before, selections, StepOf(EditKind.Other));
        }
        if (was is VimMode.Insert or VimMode.Replace && vim?.Mode is not (VimMode.Insert or VimMode.Replace) && vimPlayedOpen is { } open)
        {
            vimPlayedOpen = null;
            if (open.Document == document)
            {
                document.JoinUndoSince(open.Place);
            }
        }
        if (!entering && vim?.Mode != was)
        {
            FollowVimMode();
        }
        if (result.ToClipboard is { } copied)
        {
            SetClipboard(LineEndings.In(copied.Text, document.LineEnding), copied.Linewise);
        }
        if (result.ReadsClipboard)
        {
            BackgroundWork.Track(PutFromClipboardAsync());
        }
        Words? partly = result.Highlight is { } search ? ShowVimSearch(search) : null;
        if (result.Message is { } said)
        {
            VimSaid?.Invoke(this, new VimMessage(partly is null ? said : VimWords.SaidAndHighlighted(said, partly), result.MessageIsError));
        }
        else if (partly is not null)
        {
            VimSaid?.Invoke(this, new VimMessage(partly, Error: false));
        }
        if (result.JumpedFrom is { } from)
        {
            VimJumped?.Invoke(this, from);
        }
        if (result.Replay is { } keys)
        {
            ReplayVim(keys, result.Played);
        }
        if (result.Request is { } asked)
        {
            VimAsked?.Invoke(this, asked);
        }
        if (result.Reveals)
        {
            Reveal(selections.Primary.Caret);
        }
        FollowVimComposing();
    }

    /// <summary>Vim's words for the undo or redo just done in normal mode, as Vim says them: what it took back or made
    /// again (<paramref name="done"/>), or that there was nothing to.</summary>
    private void SayVimUndid(bool redo, bool done)
    {
        if (vim is null)
        {
            return;
        }
        Words said = redo ? VimWords.AtNewestChange : VimWords.AtOldestChange;
        if (done && vimView?.Change is { } change && TextDocument.StepOf(change.Step) is (long number, long time))
        {
            TimeSpan ago = System.Diagnostics.Stopwatch.GetElapsedTime(time);
            said = vim.Undid(change, number, ago, DateTime.Now - ago);
        }
        VimSaid?.Invoke(this, new VimMessage(said, Error: false));
    }

    /// <summary>An input method composes in insert and replace mode, on the command line and for a command waiting for its
    /// character alone, never at normal mode's commands; a composition the command line closed under is dropped.</summary>
    private void FollowVimComposing()
    {
        bool composes = vim is null or { Mode: VimMode.Insert or VimMode.Replace } or { CommandLine: not null } or { AwaitsCharacter: true };
        if (Avalonia.Input.InputMethod.GetIsInputMethodEnabled(this) != composes)
        {
            if (!composes)
            {
                EndComposition();
            }
            Avalonia.Input.InputMethod.SetIsInputMethodEnabled(this, composes);
            FollowInputMethod();
        }
    }

    /// <summary>A Vim search's matches shown as the editor's own find shows them, the one at the caret the current one;
    /// none for an empty query. Where its regex stopped at its time limit, those found before are shown and the words
    /// saying so are given back; null where every match is shown.</summary>
    private Words? ShowVimSearch(SearchQuery search)
    {
        if (search.IsEmpty)
        {
            SetHighlights([], -1);
            return null;
        }
        SearchResult found = TextSearch.FindAll(document.Snapshot, search, TextSearch.AtOnce);
        IReadOnlyList<TextRange> matches = found.Matches;
        int caret = selections.Primary.Caret;
        int current = -1;
        for (int i = 0; i < matches.Count; i++)
        {
            if (matches[i].Start == caret || (matches[i].Start <= caret && caret < matches[i].End))
            {
                current = i;
                break;
            }
        }
        SetHighlights(matches, current);
        return found.Stopped ? VimWords.HighlightedBeforeStop(matches.Count, TextSearch.RegexStopped) : null;
    }

    /// <summary>A macro's keys pressed in turn as typed, insert mode's typing done as the keymap's Enter, Backspace and
    /// Tab do, a key that types nothing as the keymap has it; a macro's own @ pressing its keys in their place, up to
    /// <see cref="Vim.MostReplayed"/> keys in all; what the first <paramref name="played"/> keys change one step of undo
    /// (<see cref="VimResult.Played"/>).</summary>
    private void ReplayVim(IReadOnlyList<string> keys, int played)
    {
        List<string> queue = [.. keys];
        if (vim is not null)
        {
            vim.Playing = true;
        }
        try
        {
            PressInTurn(queue, played);
        }
        finally
        {
            if (vim is not null)
            {
                vim.Playing = false;
            }
        }
        VimModeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PressInTurn(List<string> queue, int played)
    {
        // Each run of played keys under way: where it ends in the queue, and where the history stood as it began.
        List<(int End, long Place)> runs = played > 0 ? [(played, document.UndoPlace)] : [];
        for (int i = 0; vim is not null && i < queue.Count && i < Vim.MostReplayed; i++)
        {
            string key = queue[i];
            VimMode was = vim.Mode;
            VimResult result = vim.Press(key, document.Snapshot, selections, VimView);
            if (result.Replay is { } more)
            {
                List<string> taken = [.. more.Take(Vim.MostReplayed - queue.Count)];
                queue.InsertRange(i + 1, taken);
                runs = [.. runs.Select(run => (run.End + taken.Count, run.Place))];
                if (Math.Min(result.Played, taken.Count) is int count and > 0)
                {
                    runs.Add((i + 1 + count, document.UndoPlace));
                }
                result = result with { Replay = null };
            }
            FollowVimResult(result, was);
            for (int r = 0; result.Action is { } action && r < result.Repeat; r++)
            {
                TryExecute(action);
            }
            string? typing = key switch { VimKeys.Enter => EditorActions.NewLine, VimKeys.Backspace => EditorActions.Backspace, VimKeys.Tab => EditorActions.Indent, _ => null };
            if (!result.Taken && vim.Mode == VimMode.Insert && typing is not null)
            {
                TryExecute(typing);
            }
            else if (!result.Taken && vim.Mode == VimMode.Insert && VimKeys.IsTyped(key))
            {
                Type(key);
            }
            else if (!result.Taken && Array.FindIndex(NamedKeys, named => named.Name == key) is int at and >= 0)
            {
                PressAsKeymapHasIt(new Keystroke(NamedKeys[at].Key, NamedKeys[at].Held));
            }
            for (; runs.Count > 0 && runs[^1].End <= i + 1; runs.RemoveAt(runs.Count - 1))
            {
                EndPlayed(runs[^1].Place);
            }
        }
        for (; runs.Count > 0; runs.RemoveAt(runs.Count - 1))
        {
            EndPlayed(runs[^1].Place);
        }
    }

    /// <summary>A key a mapping's or a macro's keys press that Vim mode left: what the keymap binds it to, run here where it
    /// is the editor's own action, else asked of the host.</summary>
    private void PressAsKeymapHasIt(Keystroke stroke)
    {
        if (GesturesKeymap?.ActionFor(new Shortcut(stroke)) is { } action && !TryExecute(action))
        {
            VimAsked?.Invoke(this, new VimRequest(VimRequestKind.Action, action));
        }
    }

    /// <summary>Where the history stood as played keys began that left an insert session open, in the document they played
    /// in: what they changed joins one step with what the session types, once it ends (<see cref="EndPlayed"/>).</summary>
    private (TextDocument Document, long Place)? vimPlayedOpen;

    /// <summary>Played keys done (<see cref="VimResult.Played"/>): what they changed since <paramref name="place"/> joined into
    /// one step of undo, as Vim's undo takes them; where they left an insert session open, once it ends.</summary>
    private void EndPlayed(long place)
    {
        if (vim is { Mode: VimMode.Insert or VimMode.Replace })
        {
            vimPlayedOpen = (document, vimPlayedOpen is { } open && open.Document == document ? Math.Min(open.Place, place) : place);
            return;
        }
        document.JoinUndoSince(place);
    }

    /// <summary>A put from + or *: the system clipboard's text, read as Paste reads it, put as Vim puts it.</summary>
    private async Task PutFromClipboardAsync()
    {
        string? pasted = await ClipboardText.ReadAsync(this);
        if (vim is not null)
        {
            FollowVim(vim.PutClipboard(pasted ?? string.Empty, document.Snapshot, selections, VimView), vim.Mode);
        }
    }

    /// <summary>Whether a press is Escape to Vim mode, which takes Ctrl+[ as Escape, as Vim and a terminal do; false with
    /// Vim mode off.</summary>
    public bool IsVimEscape(KeyEventArgs e) => vim is not null && (IsEscape(e) || IsCtrlBracket(e));

    private static bool IsEscape(KeyEventArgs e) => e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None;

    private static bool IsCtrlBracket(KeyEventArgs e) => e.Key == Key.OemOpenBrackets && e.KeyModifiers == KeyModifiers.Control;

    /// <summary>Whether a press types a character: one of its own with no modifier but Shift, AltGr's on Windows, Option's
    /// on macOS.</summary>
    private static bool Types(KeyEventArgs e) =>
        e.KeySymbol is { Length: > 0 } typed && !char.IsControl(typed[0])
        && ((e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None || KeymapDispatcher.IsAltGrTyping(e)
            || (OperatingSystem.IsMacOS() && (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.Alt));

    /// <summary>The keys Vim mode names that type nothing and that its modes leave to the keymap where no mapping takes them
    /// (Delete but in normal and visual mode, Up and Down but on the command line), each with its key and the modifier its
    /// name needs (Shift held or not but for Shift+Tab): a press of the key gives its name, and a mapping's or a macro's
    /// keys press the key a name names.</summary>
    private static readonly (Key Key, KeyModifiers Held, string Name)[] NamedKeys =
    [
        (Key.Delete, KeyModifiers.None, VimKeys.Delete), (Key.Up, KeyModifiers.None, VimKeys.Up), (Key.Down, KeyModifiers.None, VimKeys.Down),
        (Key.Left, KeyModifiers.None, VimKeys.Left), (Key.Right, KeyModifiers.None, VimKeys.Right), (Key.Home, KeyModifiers.None, VimKeys.Home),
        (Key.End, KeyModifiers.None, VimKeys.End), (Key.PageUp, KeyModifiers.None, VimKeys.PageUp), (Key.PageDown, KeyModifiers.None, VimKeys.PageDown),
        (Key.Tab, KeyModifiers.Shift, VimKeys.ShiftTab),
        .. VimKeys.Functions.Select((name, at) => (Key.F1 + at, KeyModifiers.None, name)),
    ];

    /// <summary>A key press in Vim's notation: a character typed with no modifier but Shift (or the AltGr a layout types
    /// it with), Escape (Ctrl+[ too), Backspace, Enter, Tab, Ctrl and a letter, one of <see cref="NamedKeys"/>; anything
    /// else a name Vim mode leaves to the keymap.</summary>
    private static string VimKey(KeyEventArgs e)
    {
        KeyModifiers held = e.KeyModifiers & ~KeyModifiers.Shift;
        if (held == KeyModifiers.None && Array.FindIndex(NamedKeys, named => named.Key == e.Key && (named.Held == KeyModifiers.None || named.Held == e.KeyModifiers)) is int at and >= 0)
        {
            return NamedKeys[at].Name;
        }
        return held switch
        {
            _ when IsEscape(e) || IsCtrlBracket(e) => VimKeys.Escape,
            // Named so normal mode takes them: on to the keymap they would type a line break or a tab.
            KeyModifiers.None when e.Key == Key.Back => VimKeys.Backspace,
            KeyModifiers.None when e.Key == Key.Enter => VimKeys.Enter,
            KeyModifiers.None when e.Key == Key.Tab => VimKeys.Tab,
            KeyModifiers.Control when e.Key == Key.R => VimKeys.CtrlR,
            KeyModifiers.Control when e.Key == Key.V => VimKeys.CtrlV,
            KeyModifiers.Control when e.Key == Key.O => VimKeys.CtrlO,
            KeyModifiers.Control when e.Key == Key.I => VimKeys.CtrlI,
            KeyModifiers.Control when e.Key == Key.U => VimKeys.CtrlU,
            KeyModifiers.Control when e.Key == Key.W => VimKeys.CtrlW,
            // Any other Ctrl and a letter by its name, which a mapping may take and Vim mode otherwise leaves to the keymap.
            KeyModifiers.Control when e.Key is >= Key.A and <= Key.Z => VimKeys.Ctrl((char)('a' + (e.Key - Key.A))),
            KeyModifiers.None when e.KeySymbol is { Length: 1 } typed && !char.IsControl(typed[0]) => typed,
            _ when KeymapDispatcher.IsAltGrTyping(e) && e.KeySymbol is { Length: 1 } typed => typed,
            // A press whose platform gives no symbol: letters and digits by their key, as punctuation's differs by layout.
            KeyModifiers.None when e.KeySymbol is null && e.Key is >= Key.A and <= Key.Z =>
                ((char)((e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 'A' : 'a') + (e.Key - Key.A))).ToString(),
            KeyModifiers.None when e.KeySymbol is null && e.Key is >= Key.D0 and <= Key.D9 && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) =>
                ((char)('0' + (e.Key - Key.D0))).ToString(),
            _ => VimKeys.Other,
        };
    }

    /// <summary>What a change of Vim's mode changes: the caret's shape, whether an input method composes (never at normal
    /// mode's keys, which are commands), and where an insert session's step of undo begins and ends.</summary>
    private void FollowVimMode()
    {
        document.BreakUndoGroup();
        FollowVimComposing();
        VimModeChanged?.Invoke(this, EventArgs.Empty);
        RestartBlink();
        RedrawOverlay();
    }

    /// <summary>The kind of undo step an edit makes: in insert mode every edit the editor makes joins one step, Vim's.</summary>
    private EditKind StepOf(EditKind kind) => vim is { Mode: VimMode.Insert } ? EditKind.Joined : kind;

    /// <summary>Carets as normal mode lets them stand, on a character, wherever they were put (a click, the keymap's End,
    /// an undo), one put after a placeholder on the last character shown before it; a selection put there from outside
    /// Vim's keys (a drag, Select All) begins visual mode, and visual mode ends where its selections went.</summary>
    private SelectionSet VimSettled(SelectionSet carets)
    {
        if (vim is null)
        {
            return carets;
        }
        if (!followingVim && vim.FollowSelections(document.Snapshot, carets, VimView))
        {
            VimModeChanged?.Invoke(this, EventArgs.Empty);
            FollowVimComposing();
        }
        return vim.Mode == VimMode.Normal ? Vim.Settled(document.Snapshot, BeforeFolds(document.Snapshot, carets), VimView.KeepsFinalLineBreak) : carets;
    }

    /// <summary>Where visual mode's block carets stand: its cursors, while the selections shown are its own.</summary>
    private IReadOnlyList<int> VisualCursors => vim is { } v && Vim.IsVisual(v.Mode) ? v.VisualCursors(selections) : [];

    /// <summary>A caret over the character at it, as wide as the character is drawn (a tab's stretch, a wide character's two
    /// cells), one cell at a line's end: normal mode's block, or a line under it as broad as the bar caret.</summary>
    private void DrawCellCaret(DrawingContext context, TextSnapshot text, int caret, int row, double x, double y, double left, CaretShape shape)
    {
        double width = metrics.CharWidth;
        int next = TextNavigation.NextGrapheme(text, caret);
        if (next > caret && next <= text.GetLine(text.GetLineFromOffset(caret)).End)
        {
            (RowSpan span, int at) = RowOfOffset(text, caret, LeansBack(caret));
            LineView view = ViewOf(text, span);
            (int nextRow, double nextX) = Place(text, next, beforeWrap: true);
            if (at == row && view.Reordered && next <= span.End)
            {
                // Right-to-left text: over the stretch the character is drawn in, wherever its run puts it.
                ReadOnlySpan<(double From, double To)> drawn = Across(view, GapsOn(span), span.Indent, caret, next);
                (x, width) = (drawn[0].From, drawn[^1].To - drawn[0].From);
            }
            else if (nextRow == row && nextX > x)
            {
                width = nextX - x;
            }
        }
        Rect block = new(Math.Round(left + x), y, Math.Max(1, Math.Round(left + x + width) - Math.Round(left + x)), metrics.LineHeight);
        if (shape == CaretShape.Underline)
        {
            double thickness = Math.Min(CaretWidth, block.Height);
            context.FillRectangle(palette.Caret, new Rect(block.X, block.Bottom - thickness, block.Width, thickness));
            return;
        }
        context.FillRectangle(palette.BlockCaret, block);
        context.DrawRectangle(null, palette.PenOf(palette.Caret, 1), block.Deflate(0.5));
    }

    /// <summary>The editor as Vim mode sees it: its indent and line breaks, its rows for gj and gk, and the rows on screen
    /// for H, M and L.</summary>
    private sealed class EditorVimView(CodeEditor editor) : IVimView
    {
        /// <summary>Each document's marks, held by anchors so edits carry them, shared by every editor showing it.</summary>
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextDocument, VimMarks> DocumentMarks = new();

        /// <summary>The marks of the document the editor shows.</summary>
        public VimMarks Marks => DocumentMarks.GetValue(editor.document, document => new VimMarks(document));

        public IndentOptions Indent => editor.Indent;

        public string LineEnding => editor.document.LineEnding;

        public MarkupKind Markup => editor.Markup;

        public string? LineComment => editor.LineCommentPrefix;

        public int LineLength => editor.LineLength;

        public Words? Refuses => editor.IsReadOnly ? editor.ReadOnlyWhy ?? Words.Verbatim(string.Empty) : null;

        /// <summary>As the file was last read or saved.</summary>
        public bool KeepsFinalLineBreak => Vim.KeepsFinalLineBreak(editor.document.Saved);

        public int RowsAway(TextSnapshot text, int offset, int rows)
        {
            (int row, double x) = editor.Place(text, offset, editor.LeansBack(offset));
            RowMap map = editor.Rows;
            int target = map.RowOfText(Math.Clamp(map.TextRowOf(row) + rows, 0, Math.Max(0, map.TextCount - 1)));
            return target == row ? offset : editor.OffsetAtRow(text, target, x, out _);
        }

        /// <summary>The host's changes apart from Vim mode's keys, till Vim mode takes them (<see cref="TakeChanges"/>).</summary>
        private readonly List<VimHostChange> hostChanges = [];

        /// <summary>The marks and caret as the editor's undo or redo under way began, for the change it makes.</summary>
        private (IReadOnlyList<(char Name, int Offset)> Marks, int Caret)? undoing;

        public int? Mark(char name, TextSnapshot text) => Marks.Place(name, text);

        public void SetMark(char name, int offset, TextSnapshot text) => Marks.Set(name, offset);

        public void EraseMark(char name) => Marks.Erase(name);

        public bool MarkPastEnd(char name) => Marks.IsPastEnd(name);

        public void SetMarkAt(char name, int line, int column, TextSnapshot text) => Marks.SetAt(name, line, column, text, KeepsFinalLineBreak);

        public object? UndoStep => editor.document.NextUndo;

        /// <summary>The host's last change apart from Vim mode's keys, not yet taken (<see cref="TakeChanges"/>).</summary>
        public VimHostChange? Change => hostChanges.Count > 0 ? hostChanges[^1] : null;

        public IReadOnlyList<VimHostChange> TakeChanges()
        {
            VimHostChange[] taken = [.. hostChanges];
            hostChanges.Clear();
            return taken;
        }

        /// <summary>The edits the editor's Backspace made in insert mode, for Vim mode to take (<see cref="TakeBackspaced"/>).</summary>
        private readonly List<TextEdit> backspaced = [];

        /// <summary>The editor's own Backspace made <paramref name="edits"/> in insert mode, which Vim mode takes at its next key.</summary>
        public void Backspaced(IReadOnlyList<TextEdit> edits) => backspaced.AddRange(edits);

        public IReadOnlyList<TextEdit> TakeBackspaced()
        {
            TextEdit[] taken = [.. backspaced];
            backspaced.Clear();
            return taken;
        }

        /// <summary>The editor's undo or redo begins from <paramref name="caret"/>: the marks noted where they stand, for the
        /// change it makes.</summary>
        public void Undoing(int caret) => undoing = (Marks.All(editor.document.Snapshot), caret);

        /// <summary>The editor's undo or redo put the caret at <paramref name="caret"/>, null where it did nothing.</summary>
        public void Undone(int? caret)
        {
            if (caret is { } at && undoing is not null && hostChanges.Count > 0 && hostChanges[^1].Reason != ChangeReason.Edit)
            {
                hostChanges[^1] = hostChanges[^1] with { CaretAfter = at };
            }
            undoing = null;
        }

        /// <summary>A change of the document heard: kept for Vim mode where the host made it apart from Vim mode's keys
        /// (<paramref name="own"/> false) while it stood in normal mode, after those before it; with Vim mode's own, all
        /// kept forgotten.</summary>
        public void Heard(DocumentChangedEventArgs change, bool own) =>
            Hear(own ? null : new VimHostChange(change.Before, change.Edits, change.After, change.Reason,
                change.Reason == ChangeReason.Undo ? editor.document.NextRedo : editor.document.NextUndo));

        /// <summary>An undo or redo of a step that changed nothing, which raises no change: kept for Vim mode as one of no
        /// edits, as <see cref="Heard"/> keeps a change.</summary>
        public void HeardUnchanged(ChangeReason reason, bool own)
        {
            TextSnapshot text = editor.document.Snapshot;
            Hear(own ? null : new VimHostChange(text, [], text, reason, reason == ChangeReason.Undo ? editor.document.NextRedo : editor.document.NextUndo));
        }

        private void Hear(VimHostChange? change)
        {
            if (change is null)
            {
                hostChanges.Clear();
                return;
            }
            if (hostChanges.Count >= VimHostChange.MostKept)
            {
                hostChanges.RemoveAt(0);
            }
            hostChanges.Add(undoing is { } began && change.Reason != ChangeReason.Edit ? change with { Marks = began.Marks, CaretBefore = began.Caret } : change);
        }

        /// <summary>The lines the editor's folds hide in the text it shows; none in any other.</summary>
        public IReadOnlyList<(int First, int Last)> Folded(TextSnapshot text) => ReferenceEquals(text, editor.document.Snapshot) ? editor.Folding.Hidden : [];

        public void OpenFold(TextSnapshot text, int line)
        {
            if (ReferenceEquals(text, editor.document.Snapshot) && TextEditing.ShownLine(line, editor.Folding.Hidden) is var (first, last) && last > first)
            {
                editor.Unfold([first + 1]);
            }
        }

        /// <summary>The editor's fold regions in the text it shows; none in any other.</summary>
        public IReadOnlyList<(int First, int Last, bool Closed, int Depth)> Folds(TextSnapshot text) =>
            ReferenceEquals(text, editor.document.Snapshot) ? FoldActions.Lines(text, editor.FoldRegions) : [];

        public void RunFolding(TextSnapshot text, int line, string action)
        {
            if (ReferenceEquals(text, editor.document.Snapshot))
            {
                editor.RunFolding(action, line);
            }
        }

        public void FoldToLevel(TextSnapshot text, int level)
        {
            if (ReferenceEquals(text, editor.document.Snapshot))
            {
                bool[] folded = FoldActions.ToLevel(editor.FoldRegions, level);
                editor.SetFolded(i => folded[i]);
            }
        }

        public int RowsShown(TextSnapshot text) => Math.Max(1, (int)Math.Floor(editor.Bounds.Height / editor.metrics.LineHeight));

        public int RowsInSight(TextSnapshot text) => editor.RowsInSight;

        public void Place(TextSnapshot text, int offset, VimScreenLine at) => editor.PlaceLine(text, offset, at);

        public int LeftColumn
        {
            get => (int)Math.Ceiling((editor.scroll.X - 0.5) / editor.metrics.CharWidth);
            set => editor.ScrollAcrossTo(value * editor.metrics.CharWidth);
        }

        public int ColumnsShown => editor.softWrap ? 0 : editor.ColumnsInSight;

        public int PageRows(TextSnapshot text, bool down) => editor.PageRows(down, kept: 2);

        public void Scroll(int rows) => editor.ScrollTo(editor.scroll + new Vector(0, rows * editor.metrics.LineHeight));

        public int LineShown(TextSnapshot text, VimScreenLine at, int count)
        {
            double height = editor.metrics.LineHeight;
            Span<int> pinned = stackalloc int[MostStickyLines];
            int first = (int)Math.Ceiling(editor.scroll.Y / height) + editor.StickyAt(editor.scroll.Y, pinned);
            int last = Math.Min((int)Math.Floor((editor.scroll.Y + editor.RowsHeight + 0.5) / height) - 1, editor.RowCount - 1);
            last = Math.Max(first, last);
            int row = at switch
            {
                VimScreenLine.Top => (int)Math.Min(first + (long)count - 1, last),
                VimScreenLine.Bottom => (int)Math.Max(last - (long)count + 1, first),
                _ => (first + last) / 2,
            };
            return editor.Rows.LineOfRow(row).Line;
        }
    }
}
