using System.Globalization;

namespace Passenger.Win32;

/// <summary>What a person does in an edit box: the keys, the mouse, taking back, and the clipboard, each as Windows told tests/Win32Asks' typing.
/// On a Mac its own fields' keys work too: a word by Option, a line's or the text's end by Command.</summary>
internal unsafe partial class EditBox
{
    private const char Backspace = '\b', Entered = '\r', EnteredWithControl = '\n', Tabbed = '\t';

    private const char ChoosesAll = '\u0001', Copies = '\u0003', Pastes = '\u0016', Cuts = '\u0018', TakesBack = '\u001A';

    protected static bool IsMacs(HeldKeys key) => Desk.Mine.Input.Mac.HasFlag(key);

    /// <summary>What was changed last, to take back: where, what is there since, and what was there before. What is typed or deleted one after another
    /// at the same place is one.</summary>
    private (int At, int Added, string Removed)? change;

    /// <summary>Whether what is typed next still belongs to it.</summary>
    protected bool goesOn;

    /// <summary>What an input method composes, shown where one types; it is no part of the text until it is done.</summary>
    private (string Text, int At) composed = (string.Empty, 0);

    protected string Composed => composed.Text;

    /// <summary>The word a drag began in by a double click, by which it goes on.</summary>
    private (int From, int To)? word;

    private bool isDragged;

    /// <summary>Whether the caret stands at the end of its line where the next begins at the same character, as End leaves it.</summary>
    protected bool atEnd;

    private bool IsSecret => password != 0;

    private static bool IsHeld(int key) => InputCalls.GetKeyState(key) < 0;

    /// <summary>It became a password or only to be read, or neither any more: an input method is told so at once.</summary>
    private void Composes()
    {
        if (Window.RefusesComposing != (IsSecret || ReadOnly) && Desk.Focus == Window.Handle)
        {
            (Window.RefusesComposing, composed) = (IsSecret || ReadOnly, (string.Empty, 0));
            Desk.Mine.Caret.Tell(Window);
        }
    }

    /// <summary>What it is a part of takes a key, or what one types, before it does: a combo box those that go through its list.</summary>
    public Func<uint, int, bool>? KeysFirst { get; set; }

    /// <summary>What completes what is typed in it by a program's own words; none for most.</summary>
    public Completing? Completes { get; set; }

    private nint? Typed(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.SetFocus:
                InputCalls.CreateCaret(Window.Handle, 0, 1, Face.Height);
                Window.RefusesComposing = IsSecret || ReadOnly;
                PutCaret();
                InputCalls.ShowCaret(Window.Handle);
                // The foot of its edge shows where the keys are.
                Painter.Invalidate(Window, frame: true);
                Tell(EditStyle.GotKeys);
                return 0;
            case Wm.Destroy when Completes is not null:
                Completes.End();
                return null;
            case Wm.KillFocus:
                Completes?.Rest();
                (goesOn, composed) = (false, (string.Empty, 0));
                InputCalls.DestroyCaret();
                Painter.Invalidate(Window, frame: true);
                Tell(EditStyle.LostKeys);
                return 0;
            case Wm.KeyDown or Wm.SystemKeyDown or Wm.Char when Desk.Mine.Input.Composed.Text.Length == 0 && KeysFirst?.Invoke(message, (int)w) == true:
                return 0;
            case Wm.KeyDown:
                Key((int)w);
                return 0;
            case Wm.SystemKeyDown when w == VirtualKey.Backspace && !IsMacs(HeldKeys.Option):
                Undo();
                return 0;
            case Wm.SystemKeyDown when IsMacs(HeldKeys.Option) && (int)w is >= VirtualKey.PageUp and <= VirtualKey.Down or VirtualKey.Backspace or VirtualKey.Delete:
                Key((int)w);
                return 0;
            case Wm.Char:
                Type((char)w);
                return 0;
            case Wm.StartComposition or Wm.Composition or Wm.EndComposition:
                composed = message == Wm.Composition ? Desk.Mine.Input.Composed : (string.Empty, 0);
                PutCaret();
                Repaint();
                return 0;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick:
                Press(new Point((short)l, (short)(l >> 16)), twice: message == Wm.LeftButtonDoubleClick);
                return 0;
            case Wm.MouseMove when isDragged:
                Drag(new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.LeftButtonUp when isDragged:
                Desk.CaptureBy(0);
                return 0;
            case Wm.CaptureChanged:
                (isDragged, word) = (false, null);
                return 0;
            case Wm.MouseWheel when IsMultiline && !IsHeld(VirtualKey.Control):
                return Turn((short)(w >> 16)) || KeepsWheel ? 0 : null;
            case Wm.VerticalScroll:
                // The bar's own place is whole, where the message has 16 bits of it.
                return Scrolled(() => Scroll((int)w & 0xFFFF, Window.Bars[1].Dragged ?? ((int)(w >> 16) & 0xFFFF)));
            case Em.Scroll when IsMultiline:
                return Scrolled(() => Scroll((int)w & 0xFFFF, first));
            case Wm.HorizontalScroll:
                ScrollAcross((int)w & 0xFFFF, Window.Bars[0].Dragged ?? ((int)(w >> 16) & 0xFFFF));
                return 0;
            case Wm.RightButtonDown:
                InputCalls.SetFocus(Window.Handle);
                return 0;
            case Wm.ContextMenu when BarPress.OwnAt(Window, l) is not null:
                // A box of rich text has no menu there either.
                return HasMenu ? null : 0;
            case Wm.ContextMenu when HasMenu:
                Offer(l);
                return 0;
            case Wm.Copy:
                Copy();
                return 0;
            case Wm.Cut:
                // By the messages for its two halves; a password's box takes neither.
                Desk.Send(Window, Wm.Copy);
                if (!IsSecret)
                {
                    Desk.Send(Window, Wm.Clear);
                }
                return 0;
            case Wm.Paste:
                Paste();
                return 0;
            case Wm.Clear:
                Change(string.Empty);
                return 0;
            case Wm.Undo or Em.Undo:
                return Undo() ? 1 : 0;
            case Em.CanUndo:
                return change is null ? 0 : 1;
            case Em.EmptyUndoBuffer:
                change = null;
                return 0;
            case Em.ScrollCaret:
                Reveal();
                return 1;
            default:
                return null;
        }
    }

    /// <summary>Whether a Mac's Backspace with Command or Option took a line or a word away, so that the character of that key, which comes next, takes nothing more. One that comes by itself
    /// does, whatever is held: taking back what was typed sends one, as an app may.</summary>
    private bool isDeleted;

    /// <summary>What the clipboard is asked for goes by a message to the box itself, as on Windows: a masked box takes those in its place.</summary>
    private void Key(int key)
    {
        isDeleted = false;
        bool shift = IsHeld(VirtualKey.Shift), control = IsHeld(VirtualKey.Control), option = IsMacs(HeldKeys.Option), command = IsMacs(HeldKeys.Command);
        // In lines read from the right the text goes on to the left.
        key = !FromRight ? key : key == VirtualKey.Left ? VirtualKey.Right : key == VirtualKey.Right ? VirtualKey.Left : key;
        switch (key)
        {
            case VirtualKey.Left when command:
            case VirtualKey.Home when !control:
                Go(StartOfLine(), shift);
                break;
            case VirtualKey.Right when command:
            case VirtualKey.End when !control:
                Go(EndOfLine(), shift, end: true);
                break;
            case VirtualKey.Home:
            case VirtualKey.Up when command:
                Go(0, shift);
                break;
            case VirtualKey.End:
            case VirtualKey.Down when command:
                Go(Text.Length, shift);
                break;
            case VirtualKey.Left or VirtualKey.Up when key == VirtualKey.Left || !IsMultiline:
                Go(start < end && !shift ? start : control || option ? WordBefore(caret) : Previous(caret), shift);
                break;
            case VirtualKey.Right or VirtualKey.Down when key == VirtualKey.Right || !IsMultiline:
                Go(start < end && !shift ? end : control || option ? WordAfter(caret) : Following(caret), shift);
                break;
            case VirtualKey.Up or VirtualKey.Down when !control:
                Across(key == VirtualKey.Up ? -1 : 1, shift);
                break;
            case VirtualKey.PageUp or VirtualKey.PageDown when IsMultiline:
                Page(key == VirtualKey.PageUp ? -1 : 1, shift);
                break;
            case VirtualKey.Tab when control && IsMultiline:
                // Tab alone goes on to the next control, unless the program has it be written.
                Change("\t");
                break;
            case VirtualKey.Delete when shift && !control && !option:
                Desk.Send(Window, Wm.Cut);
                break;
            case VirtualKey.Delete when start == end:
                int next = start;
                while (!option && !control && next < Text.Length && IsUnseen(next))
                {
                    next++;
                }
                Delete(next, option || control ? WordAfter(caret) : Following(next));
                break;
            case VirtualKey.Delete:
                Change(string.Empty);
                break;
            case VirtualKey.Insert when control:
                Desk.Send(Window, Wm.Copy);
                break;
            case VirtualKey.Insert when shift:
                Desk.Send(Window, Wm.Paste);
                break;
            case VirtualKey.Backspace when option || command:
                isDeleted = true;
                Delete(start < end ? start : command ? StartOfLine() : WordBefore(caret), end);
                break;
        }
    }

    private void Type(char typed)
    {
        switch (typed)
        {
            case ChoosesAll:
                Select(0, -1);
                break;
            case Copies:
                Desk.Send(Window, Wm.Copy);
                break;
            case Cuts when start < end && !ReadOnly:
                Desk.Send(Window, Wm.Cut);
                break;
            case Pastes when !ReadOnly:
                Desk.Send(Window, Wm.Paste);
                break;
            case TakesBack:
                Desk.Send(Window, Wm.Undo);
                break;
            case Backspace when isDeleted:
                isDeleted = false;
                break;
            case Backspace when start < end:
                Change(string.Empty);
                break;
            case Backspace:
                // What isn't seen before the caret stays, and the letter before that goes.
                int before = start;
                while (before > 0 && IsUnseen(before - 1))
                {
                    before--;
                }
                Delete(Previous(before), before);
                break;
            case Entered or EnteredWithControl when IsMultiline:
                Insert(Break);
                break;
            case Tabbed when IsMultiline:
                Insert("\t");
                break;
            default:
                if (!char.IsControl(typed))
                {
                    Insert(typed.ToString());
                }
                break;
        }
    }

    /// <summary>How many letters may still come in place of what is chosen.</summary>
    protected int Room => most - (Text.Length - (end - start));

    /// <summary>What a key types: as much of it as there is room for, in the case its style asks for.</summary>
    protected virtual void Insert(string typed)
    {
        const uint Upper = 0x8, Lower = 0x10, Number = 0x2000;
        if (Window.Has(Number) && !typed.All(char.IsAsciiDigit))
        {
            return;
        }
        typed = Window.Has(Upper) ? typed.ToUpper(CultureInfo.CurrentCulture) : Window.Has(Lower) ? typed.ToLower(CultureInfo.CurrentCulture) : typed;
        int room = Room;
        if (room <= 0 || (room < typed.Length && typed == Break))
        {
            Tell(EditStyle.Full);
            return;
        }
        Change(typed.Length > room ? typed[..room] : typed, typesOn: true);
    }

    /// <summary>Puts text in place of what is chosen as a person does, to be taken back; one that is only read is left as it is.</summary>
    protected virtual void Change(string text, bool typesOn = false)
    {
        if (ReadOnly || (text.Length == 0 && start == end))
        {
            return;
        }
        if (typesOn && goesOn && start == end && change is { } last && start == last.At + last.Added)
        {
            change = last with { Added = last.Added + text.Length };
        }
        else if (!(text.Length == 0 && Continues()))
        {
            change = (start, text.Length, Text[start..end]);
        }
        (goesOn, deleted, modified) = (typesOn, text.Length == 0, true);
        if (IsMultiline && text.Length > 0 && start < end)
        {
            // Several lines tell of what goes and of what comes, each by itself.
            Replace(string.Empty);
        }
        Replace(text);
    }

    /// <summary>Whether the last change was a deleting, which another right beside it is put together with, wherever the caret went between.</summary>
    private bool deleted;

    private bool Continues()
    {
        if (!deleted || change is not { Added: 0 } last || (start != last.At && end != last.At))
        {
            return false;
        }
        string removed = Text[start..end];
        change = start == last.At ? last with { Removed = last.Removed + removed } : (start, 0, removed + last.Removed);
        return true;
    }

    private void Delete(int from, int to)
    {
        if (!ReadOnly && from != to)
        {
            (anchor, caret) = (from, to);
            Change(string.Empty);
        }
    }

    /// <summary>Puts back what was there before the last change, chosen, which can be taken back itself.</summary>
    protected virtual bool Undo()
    {
        if (change is not { } last || ReadOnly)
        {
            return false;
        }
        string added = Text.Substring(last.At, last.Added);
        (anchor, caret, goesOn, deleted) = (last.At, last.At + last.Added, false, false);
        if (IsMultiline && last.Added > 0)
        {
            // Windows' takes away what was typed by a key of its own, which the program hears.
            Desk.Send(Window, Wm.Char, Backspace);
            (anchor, caret) = (Math.Min(last.At, Text.Length), Math.Min(last.At, Text.Length));
            if (last.Removed.Length > 0)
            {
                Replace(last.Removed);
            }
        }
        else
        {
            Replace(last.Removed);
        }
        change = (last.At, last.Removed.Length, added);
        (anchor, caret) = (last.At, last.At + last.Removed.Length);
        modified = true;
        Moved();
        return true;
    }

    /// <summary>A password is never copied, whoever asks.</summary>
    protected virtual void Copy()
    {
        if (start < end && !IsSecret)
        {
            Clip.Put(Text[start..end]);
        }
    }

    /// <summary>What another program copied has its line breaks as it likes; a single line takes no more than the first.</summary>
    protected virtual void Paste()
    {
        if (ReadOnly || Clip.Text is not { Length: > 0 } text)
        {
            return;
        }
        int ends = IsMultiline ? -1 : text.AsSpan().IndexOfAny('\r', '\n');
        text = ends >= 0 ? text[..ends] : text;
        if (text.Length > 0)
        {
            Insert(text);
        }
    }

    private void Go(int to, bool chooses, bool end = false)
    {
        (caret, anchor, goesOn, atEnd) = (to, chooses ? anchor : to, false, end);
        Moved();
    }

    /// <summary>The caret went somewhere: it is brought in sight, and what is chosen drawn.</summary>
    protected virtual void Moved()
    {
        Reveal();
        Repaint();
    }

    /// <summary>Whether a character is in the text and shows nowhere: the caret passes over it with the one behind.</summary>
    protected virtual bool IsUnseen(int at) => false;

    private int Previous(int at)
    {
        while (at > 0 && IsUnseen(at - 1))
        {
            at--;
        }
        if (at <= 0)
        {
            return 0;
        }
        int from = Math.Max(0, at - LongestElement);
        ReadOnlySpan<char> before = Text.AsSpan(from, at - from);
        int last = 0;
        for (int i = 0; i < before.Length;)
        {
            last = i;
            i += StringInfo.GetNextTextElementLength(before[i..]);
        }
        return from + last;
    }

    /// <summary>The longest run of characters that make one sign on the screen which is looked for: a family's face takes eleven.</summary>
    private const int LongestElement = 32;

    private int Following(int at)
    {
        while (at < Text.Length && IsUnseen(at))
        {
            at++;
        }
        return at >= Text.Length ? Text.Length : at + StringInfo.GetNextTextElementLength(Text.AsSpan(at, Math.Min(LongestElement, Text.Length - at)));
    }

    /// <summary>Whether a character is the room between two words; one that isn't seen parts none.</summary>
    private bool IsRoom(int at) => char.IsWhiteSpace(Text[at]) && !IsUnseen(at);

    private static bool IsBreak(char c) => c is '\r' or '\n';

    /// <summary>Where a word begins, back from a place: a line's end is a stop too. A password shows nothing of its words.</summary>
    private int WordBefore(int at)
    {
        if (IsSecret)
        {
            return 0;
        }
        if (at > 0 && IsBreak(Text[at - 1]))
        {
            return Previous(at);
        }
        while (at > 0 && IsRoom(at - 1) && !IsBreak(Text[at - 1]))
        {
            at--;
        }
        while (at > 0 && !IsRoom(at - 1))
        {
            at--;
        }
        return at;
    }

    private int WordAfter(int at)
    {
        if (IsSecret)
        {
            return Text.Length;
        }
        if (at < Text.Length && IsBreak(Text[at]))
        {
            return Following(at);
        }
        while (at < Text.Length && !IsRoom(at))
        {
            at++;
        }
        while (at < Text.Length && IsRoom(at) && !IsBreak(Text[at]))
        {
            at++;
        }
        return at;
    }

    /// <summary>The line the caret stands on: where one wraps, the character at the break is the next line's, but for End.</summary>
    protected int CaretLine
    {
        get
        {
            int line = LineOf(caret);
            return atEnd && line > 0 && Lines[line].Start == caret && !IsBreak(Text[caret - 1]) ? line - 1 : line;
        }
    }

    /// <summary>A wrapped line's first character is the last one's end as well, and from there Home goes to where that begins.</summary>
    private int StartOfLine()
    {
        int line = LineOf(caret);
        return Lines[line].Start is var from && from == caret && line > 0 && !IsBreak(Text[caret - 1]) ? Lines[line - 1].Start : from;
    }

    private int EndOfLine() => Lines[LineOf(caret)] is var (from, length) ? from + length : caret;

    /// <summary>The caret goes some lines up or down, to the character nearest to where it stands across.</summary>
    private void Across(int lines, bool chooses)
    {
        int line = CaretLine, to = Math.Clamp(line + lines, 0, Lines.Count - 1);
        if (to != line)
        {
            GoIn(to, CaretPlace().X, chooses);
        }
    }

    private void GoIn(int line, int x, bool chooses)
    {
        (int at, bool isEnd) = NearestIn(line, x);
        Go(at, chooses, isEnd);
    }

    /// <summary>A page is what shows but for a line, and the caret stays at its row.</summary>
    private void Page(int pages, bool chooses)
    {
        int row = CaretLine - first, x = CaretPlace().X;
        first = Math.Clamp(first + (pages * Math.Max(1, Rows - 1)), 0, LastFirst);
        Bars();
        GoIn(Math.Clamp(first + row, 0, Lines.Count - 1), x, chooses);
    }

    protected virtual void Press(Point at, bool twice)
    {
        (int pressed, int line) = CharacterAt(at);
        Desk.CaptureBy(Window.Handle);
        isDragged = true;
        if (twice)
        {
            word = WordAt(pressed);
            (anchor, caret, atEnd, goesOn) = (word.Value.From, word.Value.To, false, false);
            Moved();
            return;
        }
        Go(pressed, IsHeld(VirtualKey.Shift), end: LineOf(pressed) > line);
    }

    /// <summary>A word with the spaces behind it.</summary>
    protected (int From, int To) WordAt(int at)
    {
        if (IsSecret)
        {
            return (0, Text.Length);
        }
        int from = at < Text.Length && !char.IsWhiteSpace(Text[at]) ? at : at > 0 && !IsBreak(Text[at - 1]) ? WordBefore(at) : at;
        while (from > 0 && !char.IsWhiteSpace(Text[from - 1]) && from == at)
        {
            from = WordBefore(from);
        }
        return (from, from < Text.Length && IsBreak(Text[from]) ? from : WordAfter(from));
    }

    private void Drag(Point at)
    {
        int over = CharacterAt(at).Character;
        if (word is var (from, to))
        {
            (int begins, int ends) = WordAt(over);
            (anchor, caret) = over < from ? (to, begins) : (from, Math.Max(to, ends));
        }
        else
        {
            caret = over;
        }
        (atEnd, goesOn) = (false, false);
        if (IsMultiline && (at.Y < 0 || at.Y >= Client.Height))
        {
            first = Math.Clamp(first + (at.Y < 0 ? -1 : 1), 0, LastFirst);
            caret = NearestIn(at.Y < 0 ? first : Math.Min(Lines.Count - 1, first + Rows - 1), at.X).At;
            Bars();
        }
        Moved();
    }

    /// <summary>Whether the wheel is the box's own also where there is nothing to scroll, as a rich one's is.</summary>
    protected virtual bool KeepsWheel => false;

    /// <summary>The wheel by its notches; whether there is anything to scroll, else it is for whoever holds the box.</summary>
    private bool Turn(int by)
    {
        const int Notch = 120, LinesEach = 3;
        turned += by;
        int lines = turned * LinesEach / Notch;
        turned -= lines * Notch / LinesEach;
        if (LastFirst == 0)
        {
            return false;
        }
        ScrollTo(first - lines);
        return true;
    }

    private int turned;

    private void Scroll(int what, int where) => ScrollTo(what switch
    {
        0 => first - 1, 1 => first + 1, 2 => first - Math.Max(1, Rows - 1), 3 => first + Math.Max(1, Rows - 1), 4 or 5 => where, 6 => 0, 7 => LastFirst, _ => first,
    });

    /// <summary>By how many lines it was scrolled, with a mark that it was; nothing where it stayed.</summary>
    private nint Scrolled(Action scroll)
    {
        int before = first;
        scroll();
        return first == before ? 0 : (nint)(uint)((ushort)(first - before) | (1 << 16));
    }

    protected void ScrollTo(int line)
    {
        int to = Math.Clamp(line, 0, LastFirst);
        if (to != first)
        {
            first = to;
            Bars();
            PutCaret();
            Repaint();
            Tell(EditStyle.ScrolledDown);
        }
    }

    private void ScrollAcross(int what, int where)
    {
        int widest = MostAcross;
        int to = Math.Clamp(what switch { 0 => across - Face.MiddleWidth, 1 => across + Face.MiddleWidth, 2 => across - RoomAcross, 3 => across + RoomAcross, 4 or 5 => where, 6 => 0, 7 => widest, _ => across }, 0, widest);
        if (to != across)
        {
            across = to;
            Bars();
            PutCaret();
            Repaint();
            Tell(EditStyle.ScrolledAcross);
        }
    }

    /// <summary>Scrolls no more than it must for the caret to show: down by lines; across to the box's side, but for one that lies before what shows, which
    /// comes a quarter in, and one behind it a quarter from the end, as far as there is text.</summary>
    protected virtual void Reveal()
    {
        const int Quarter = 4;
        int most = MostAcross;
        int line = CaretLine, before = first;
        first = Math.Clamp(line < first ? line : line >= first + Rows ? line - Rows + 1 : first, 0, LastFirst);
        if (ScrollsAcross)
        {
            int x = CaretPlace().X - Origin.X - left;
            if (x < 0)
            {
                across = Math.Clamp(across + x - (RoomAcross / Quarter) + 1, 0, most);
            }
            else if (x > RoomAcross + Beyond)
            {
                across = Math.Clamp(across + x - (RoomAcross * (Quarter - 1) / Quarter), 0, most);
            }
        }
        if (before != first || IsMultiline)
        {
            Bars();
        }
        PutCaret();
    }

    /// <summary>Puts the caret where one types, and out of sight where that has been scrolled away.</summary>
    protected void PutCaret()
    {
        const int OutOfSight = -20000;
        if (Desk.Focus != Window.Handle)
        {
            return;
        }
        Point at = CaretPlace();
        int line = CaretLine;
        bool isSeen = !IsMultiline || (line >= first && line < first + Rows);
        if (isSeen && composed.Text.Length > 0)
        {
            at = at with { X = at.X + Face.Width(composed.Text.AsSpan(0, Math.Clamp(composed.At, 0, composed.Text.Length)), kerned: true) };
        }
        // At the end of a text longer than the box it stands on the box's last column.
        InputCalls.SetCaretPos(isSeen ? Math.Min(at.X, Math.Max(Origin.X, (given is { } own ? own.Right : Client.Width - Origin.X) - 1)) : OutOfSight, isSeen ? at.Y : OutOfSight);
    }

    private Point CaretPlace()
    {
        int line = CaretLine;
        (int Start, int Length) held = Lines[line];
        return new Point(LeftOf(held) + CaretIn(held, composed.Text.Length > 0 ? GivesWay(held).From : caret - held.Start), TopOf(line));
    }

    /// <summary>From where to where on the caret's line what is composed stands in place of the text: what is chosen there goes once it is done, and is
    /// there again where it is given up. Until then the text holds it, as Windows' own does.</summary>
    protected (int From, int To) GivesWay((int Start, int Length) line) =>
        end > start ? (Math.Clamp(start - line.Start, 0, line.Length), Math.Clamp(end - line.Start, 0, line.Length)) : (caret - line.Start, caret - line.Start);
}
