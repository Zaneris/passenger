using SkiaSharp;

namespace Passenger.Win32;

/// <summary>An edit box: its text in lines, what of it is chosen, and how it is shown.</summary>
internal unsafe partial class EditBox(Window window) : SystemControl(window)
{
    /// <summary>The room round the text: before a single line, and round several.</summary>
    private const int Before = 1, Around = 4;

    /// <summary>What a line past the last is told as: a word of 32 bits, not as long as a message's answer.</summary>
    private static readonly nint NoLine = unchecked((nint)0xFFFFFFFF);

    private const uint FootColor = 0xFF838383, KeysFootColor = 0xFF0067C0, SideColor = 0xFFECECEC, InnerColor = 0xFFFEFEFE;

    /// <summary>Where the choosing began, and where the caret is, which is its other end.</summary>
    protected int anchor;
    protected int caret;

    private int left;
    private int right;
    protected int first;

    /// <summary>How far what it shows is scrolled to the side.</summary>
    protected int across;

    /// <summary>The scroll bars its style gives it, there or not at the moment.</summary>
    private readonly bool barDown = window.Has(Style.VerticalScroll);
    private readonly bool barAcross = window.Has(Style.HorizontalScroll);

    private char password = window.Has(EditStyle.Password) ? Face.Dot : default;
    private int most = 30000;
    private bool isEndless;
    protected bool modified;
    private string cue = string.Empty;

    protected int start => Math.Min(anchor, caret);

    protected int end => Math.Max(anchor, caret);

    /// <summary>Where the caret stands, and what is chosen; null in a password's box, of which nobody is told how long it is.</summary>
    public (int Caret, int Start, int End)? Stands => IsSecret ? null : (caret, start, end);

    /// <summary>How many whole lines show, and the last that can be the first of them.</summary>
    private int Rows => RowsIn(Client.Height);

    protected virtual int RowsIn(int height) => Math.Max(1, (given is { } own ? own.Height : height - (2 * Origin.Y)) / Math.Max(1, Face.Height));

    protected virtual int LastFirst => IsMultiline ? Math.Max(0, Lines.Count - Rows) : 0;

    /// <summary>Whether a line may go on past its side.</summary>
    private bool ScrollsAcross => !IsMultiline || !Wraps;

    protected bool Wraps => IsMultiline && !Window.Has(EditStyle.AutoScrollAcross) && !barAcross;

    /// <summary>The room for a line's text, within which the caret stays.</summary>
    private int RoomAcross => RoomIn(Client.Width);

    private int RoomIn(int width) => Math.Max(1, (given is { } own ? own.Width : width - (2 * Origin.X) - left - right) - 1);

    /// <summary>The caret at the end of a single line may stand a pixel beyond, and is shown on the last one.</summary>
    private int Beyond => IsMultiline ? 0 : 1;

    private int MostAcross => Math.Max(0, Widest - RoomAcross - Beyond);

    private int Widest => Enumerable.Range(0, Lines.Count).Max(line => SizeOf(line).Wide);

    protected bool ReadOnly { get; private set; } = window.Has(EditStyle.ReadOnly);

    protected bool IsMultiline => Window.Has(EditStyle.Multiline);

    /// <summary>The margins it has before its program says any, which its text already stands in by.</summary>
    private int OwnMargin => IsMultiline ? Around - Before : 0;

    /// <summary>The rectangle its program had it lay its lines in, its margins taken off; null where it has all of its box for them.</summary>
    private Rect? given;

    /// <summary>How large the box was then.</summary>
    private (int Wide, int High) givenIn;

    private (int Wide, int High) Whole => (Window.Bounds.Width, Window.Bounds.Height);

    /// <summary>The pixel within its edge that stays free, where it has one.</summary>
    private int Inside => Edge is null && !Window.Has(Style.Border) ? 0 : Before;

    /// <summary>The rectangle it lays its lines in by itself. One with no room at all says what a box of 80 by 16 would.</summary>
    private Rect Laid
    {
        get
        {
            const int WideOfNone = 80, HighOfNone = 16;
            (int from, int until) = (Origin.X + left, Origin.X + right);
            if (Client.Width <= 0 || Client.Height <= 0)
            {
                return new Rect(from, 0, WideOfNone - until, HighOfNone);
            }
            int top = IsMultiline ? Origin.Y : Client.Height > Face.Height ? Lowered : 0;
            return new Rect(from, top, Client.Width - until, IsMultiline ? Client.Height - Origin.Y : Math.Min(Client.Height, top + Face.Height));
        }
    }

    /// <summary>Where its words begin: one within another control, with no edge of its own, at its very side.</summary>
    protected virtual Point Origin => given is { } own ? new Point(own.Left - left, own.Top) : IsMultiline ? new Point(Around - Before + Inside, Inside) : new Point(Inside, 0);

    protected override ControlEdge? Edge => !Window.HasExtended(ExtendedStyle.ClientEdge) ? null : Window.IsEnabled ? Desk.Focus == Window.Handle ? new ControlEdge(SideColor, InnerColor, KeysFootColor, FootHeight: 2) : new ControlEdge(SideColor, InnerColor, FootColor) : new ControlEdge(SideColor, 0xFFFBFBFB, 0xFFEDEDED);

    /// <summary>A single line in a box of its own lies one row lower than it says.</summary>
    private int Lowered => !IsMultiline && (Window.HasExtended(ExtendedStyle.ClientEdge) || Window.Has(Style.Border)) ? 1 : 0;

    protected string Text => Window.Text;

    /// <summary>What a line break is in its text.</summary>
    protected virtual string Break => "\r\n";

    /// <summary>Breaks its text into lines from a paragraph's beginning until another's, or to its end: at each line break, and where several lines wrap, at words.</summary>
    protected virtual void Fold(int from, int until, List<(int Start, int Length)> made)
    {
        bool wraps = Wraps;
        int room = Math.Max(1, given is { } own ? own.Width : Client.Width - (2 * Origin.X) - left - right);
        while (true)
        {
            int ends = IsMultiline ? Text.AsSpan(from).IndexOfAny('\r', '\n') : -1;
            int length = ends < 0 ? Text.Length - from : ends;
            if (wraps)
            {
                int at = from;
                while (at < from + length)
                {
                    int fits = Fitting(at, from + length, room);
                    made.Add((at, fits));
                    at += fits;
                }
            }
            if (!wraps || length == 0)
            {
                made.Add((from, length));
            }
            from += length + (ends < 0 ? 0 : Text.AsSpan(from + length).StartsWith("\r\n") ? 2 : 1);
            if (ends < 0 || from == until)
            {
                return;
            }
        }
    }

    /// <summary>How many characters from a place fit in a line: whole words, or as much of one as there is room for.</summary>
    private int Fitting(int from, int to, int room)
    {
        int width = 0;
        int word = from;
        for (int at = from; at < to; at++)
        {
            width += Face.Advance(Text[at]);
            if (width > room && Text[at] != ' ')
            {
                return Math.Max(1, (word > from ? word : at) - from);
            }
            word = Text[at] == ' ' ? at + 1 : word;
        }
        return to - from;
    }

    /// <summary>What more it has to tell of a change, before of the change itself.</summary>
    protected virtual void Telling()
    {
    }

    /// <param name="isLaid">Whether its lines are laid out as they are now, by <see cref="Lay"/>; else all of them are again.</param>
    protected void Changed(bool told, bool isLaid = false)
    {
        lines = isLaid ? lines : null;
        (anchor, caret) = (Math.Min(anchor, Text.Length), Math.Min(caret, Text.Length));
        (first, across) = (Math.Min(first, LastFirst), ScrollsAcross ? Math.Min(across, MostAcross) : 0);
        Bars();
        PutCaret();
        Repaint();
        Telling();
        if (told)
        {
            TellChange();
        }
    }

    /// <summary>Tells the program that the text is another.</summary>
    protected virtual void TellChange()
    {
        Tell(EditStyle.Updated);
        Tell(EditStyle.Changed);
    }

    /// <summary>Whether its scroll bars stay where it needs none.</summary>
    protected virtual bool KeepsBars => true;

    /// <summary>The scroll bars its style gives it.</summary>
    private void Bars()
    {
        if (!IsMultiline || !(barDown || barAcross))
        {
            return;
        }
        (Extent? beside, Extent? down) = Settle(room => (barAcross ? new Extent(Widest, RoomIn(room.Width), KeepsBars) : null, barDown ? new Extent(Lines.Count, RowsIn(room.Height), KeepsBars) : null));
        if (down is { } lines)
        {
            Scrolls(upright: true, lines, first);
        }
        if (beside is { } wide)
        {
            Scrolls(upright: false, wide, across);
        }
    }

    protected override void FontChanged()
    {
        given = null;
        // It has the font's own margins then, whatever its program had it have before.
        (left, right) = IsMultiline && this is not RichBox ? (Face.Margins.Left - OwnMargin, Face.Margins.Right - OwnMargin) : (0, 0);
        Changed(told: false);
    }

    /// <summary>Has it lay its lines in a rectangle of its program's, or in all of its box again, as it does once it is sized or has another font. One edge of its box takes a pixel off each side, and one
    /// that holds nothing is passed over; a single line has none, and a box of rich text's isn't taken yet.</summary>
    private void LayIn(Rect* asked)
    {
        if (!IsMultiline || this is RichBox)
        {
            return;
        }
        int edge = Inside;
        if (asked != null && (asked->Right <= asked->Left || asked->Bottom <= asked->Top))
        {
            return;
        }
        given = asked == null ? null : new Rect(asked->Left + edge, asked->Top + edge, asked->Right - edge, asked->Bottom - edge);
        givenIn = Whole;
        Changed(told: false);
    }

    /// <summary>Where a line is drawn from above, how high it is, and the line at a place down the box.</summary>
    protected virtual int TopOf(int line) => Origin.Y + Lowered + ((line - first) * Face.Height);

    protected virtual int HeightOf(int line) => Face.Height;

    protected virtual int LineAt(int y) => Math.Clamp(first + ((y - Origin.Y) / Math.Max(1, Face.Height)), 0, Lines.Count - 1);

    /// <summary>Where a line's text begins across, as its alignment has it.</summary>
    protected virtual int LeftOf((int Start, int Length) line)
    {
        int room = given is { } own ? own.Width : Client.Width - Origin.X - (IsMultiline ? Origin.X : Before) - left - right;
        int width = WideOf(line);
        return Origin.X + left - across + ((Window.Style & EditStyle.AlignMask) switch { EditStyle.Center => Math.Max(0, (room - width) / 2), EditStyle.Right => Math.Max(0, room - width), _ => 0 });
    }

    private string Shown => password == 0 ? Text : new string(password, Text.Length);

    /// <summary>The tab stops it was given, in quarters of the face's middle width; none for its own.</summary>
    private int[] stops = [];

    /// <summary>The next tab stop past a place in a line: every eighth column, every so many where it was given one, or the next of several.</summary>
    private int StopAfter(int at)
    {
        const int Quarters = 4, Own = 32;
        int[] places = [.. stops.Select(stop => stop * Face.MiddleWidth / Quarters)];
        int every = Math.Max(1, places.Length == 1 ? places[0] : Own * Face.MiddleWidth / Quarters);
        return places.Length > 1 && places.FirstOrDefault(place => place > at) is > 0 and int next ? next : ((at / every) + 1) * every;
    }

    /// <summary>How far into a line so many of its characters reach, tabs at their stops.</summary>
    protected virtual int Along((int Start, int Length) line, int count)
    {
        ReadOnlySpan<char> text = Shown.AsSpan(line.Start, Math.Clamp(count, 0, line.Length));
        int at = 0;
        while (text.IndexOf('\t') is >= 0 and int tab)
        {
            at = StopAfter(at + Face.Width(text[..tab], kerned: true));
            text = text[(tab + 1)..];
        }
        // A character before one it is drawn closer to ends as much earlier.
        int next = line.Start + count;
        bool isWithin = count > 0 && count < line.Length && text.Length > 0 && Shown[next] != '\t' && !Shaped.Needs(text);
        return at + (isWithin ? Face.Width([.. text, Shown[next]], kerned: true) - Face.Advance(Shown[next]) : Face.Width(text, kerned: true));
    }

    /// <summary>The character of a line that begins nearest to a place across the box; a wrapped line's end is where the next begins, and stands at
    /// the first of the two.</summary>
    private (int At, bool AtEnd) NearestIn(int line, int x)
    {
        (int Start, int Length) held = Lines[line];
        int from = LeftOf(held), at = held.Start, ends = held.Start + held.Length;
        if (ReachesOf(held) is { } reaches)
        {
            at = NearestTo(held, reaches, x - from);
            return (at, at == ends && line + 1 < Lines.Count && Lines[line + 1].Start == ends);
        }
        // By halves to where the line reaches the place, and from a little before that by one character after the other, as each is measured from the line's beginning.
        (int before, int past) = (0, held.Length);
        while (past - before > 1)
        {
            int middle = (before + past) / 2;
            (before, past) = Along(held, middle) <= x - from ? (middle, past) : (before, middle);
        }
        for (int back = 0; back < 2 && before > 0; back++)
        {
            before = Math.Max(0, Previous(held.Start + before) - held.Start);
        }
        at += before;
        while (at < ends)
        {
            int next = Math.Min(ends, Following(at));
            if (x < from + ((Along(held, at - held.Start) + Along(held, next - held.Start) + 1) / 2))
            {
                break;
            }
            at = next;
        }
        return (at, at == ends && line + 1 < Lines.Count && Lines[line + 1].Start == ends);
    }

    protected virtual void Select(int from, int to)
    {
        if (from < 0)
        {
            anchor = caret;
        }
        else
        {
            int last = to < 0 ? Text.Length : Math.Min(to, Text.Length);
            (anchor, caret) = (Math.Min(from, last), Math.Max(Math.Min(from, Text.Length), last));
        }
        (goesOn, deleted, atEnd) = (false, false, false);
        if (!IsMultiline)
        {
            Reveal();
        }
        PutCaret();
        Repaint();
    }

    /// <summary>Text put in place of what is chosen, the caret after it.</summary>
    /// <param name="keeps">What is to be done about it before the program hears of it, as that may change the text again.</param>
    protected void Replace(string text, Action? keeps = null)
    {
        int at = start, gone = end - start;
        Window.Text = Text[..at] + text + Text[end..];
        Edited(at, gone, text.Length);
        Lay(at, gone, text.Length);
        // What is deleted at a wrapped line's end leaves the caret there.
        (anchor, caret, atEnd) = (at + text.Length, at + text.Length, text.Length == 0);
        Reveal();
        keeps?.Invoke();
        Changed(told: true, isLaid: true);
    }

    /// <summary>Its text has changed at a place, so much of it gone and so much come, and nothing is laid out by it yet.</summary>
    protected virtual void Edited(int at, int removed, int added)
    {
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        if (Typed(message, w, l) is { } done)
        {
            return done;
        }
        switch (message)
        {
            case Wm.SetText:
                int before = Text.Length;
                // Kept by itself, of any length, where a plain window holds no more than 65,535 letters.
                Window.Text = l == 0 ? string.Empty : new string((char*)l);
                Edited(0, before, Text.Length);
                (anchor, caret, first, across, change, goesOn, atEnd, modified, composed) = (0, 0, 0, 0, null, false, false, false, (string.Empty, 0));
                Changed(told: true);
                return 1;
            case Wm.Size:
                // Its scroll bars come and go within the same box.
                given = Whole == givenIn ? given : null;
                Changed(told: false);
                return 0;
            case Wm.GetDialogCode:
                const int WantsArrows = 0x1, WantsAll = 0x4, SelectsAll = 0x8, WantsCharacters = 0x80;
                return WantsArrows | SelectsAll | WantsCharacters | (IsMultiline ? WantsAll : 0);
            case Em.GetSel:
                if (w != 0)
                {
                    *(int*)w = start;
                }
                if (l != 0)
                {
                    *(int*)l = end;
                }
                return (int)WindowKeeper.Pair(start, end);
            case Em.SetSel:
                Select((int)w, (int)l);
                return 1;
            case Em.ReplaceSel:
                string put = l == 0 ? string.Empty : new string((char*)l);
                change = w != 0 ? (start, put.Length, Text[start..end]) : null;
                (goesOn, modified) = (false, true);
                Replace(put);
                return 0;
            case Em.GetRect:
                *(Rect*)l = given ?? Laid;
                return 0;
            case Em.SetRect or Em.SetRectQuietly:
                LayIn((Rect*)l);
                return 0;
            case Em.GetModify:
                return modified ? 1 : 0;
            case Em.SetModify:
                modified = w != 0;
                return 0;
            case Em.GetLineCount:
                return Lines.Count;
            case Em.LineIndex:
                int asked = (int)w == -1 ? LineOf(start) : (int)w;
                return asked < Lines.Count ? Lines[asked].Start : IsMultiline ? NoLine : 0;
            case Em.LineLength:
                return Lines[LineOf((int)w == -1 ? start : (int)w)].Length;
            case Em.LineFromChar:
                return LineOf((int)w == -1 ? start : (int)w);
            case Em.GetFirstVisibleLine:
                return IsMultiline ? first : 0;
            case Em.LineScroll:
                ScrollTo(first + (int)l);
                return IsMultiline ? 1 : 0;
            case Em.GetLine:
                if ((int)w >= (IsMultiline ? Lines.Count : 1))
                {
                    return 0;
                }
                // The room there is stands in the first of it, and nothing ends what is put there.
                ReadOnlySpan<char> words = Text.AsSpan(Lines[(int)w].Start, Lines[(int)w].Length);
                words = words[..Math.Min(words.Length, *(ushort*)l)];
                words.CopyTo(new Span<char>((void*)l, words.Length));
                return words.Length;
            case Em.SetTabStops:
                stops = w == 0 || l == 0 ? [] : new ReadOnlySpan<int>((void*)l, (int)w).ToArray();
                return 1;
            case Em.PosFromChar:
                return PlaceOf((int)w) is { } place ? WindowKeeper.Pair(place.X, place.Y) : -1;
            case Em.CharFromPos:
                Point asks = new((short)l, (short)(l >> 16));
                if (!Client.Holds(asks))
                {
                    return -1;
                }
                (int character, int line) = CharacterAt(asks);
                return WindowKeeper.Pair(character, line);
            case Em.LimitText:
                (most, isEndless) = (w == 0 ? int.MaxValue : (int)w, w == 0);
                return 0;
            case Em.GetLimitText:
                return most < int.MaxValue ? most : !IsMultiline ? int.MaxValue - 1 : isEndless ? NoLine : most;
            case Em.SetPasswordChar:
                password = (char)w;
                Composes();
                Repaint();
                return 0;
            case Em.GetPasswordChar:
                return password;
            case Em.SetReadOnly:
                ReadOnly = w != 0;
                Window.Style = ReadOnly ? Window.Style | EditStyle.ReadOnly : Window.Style & ~EditStyle.ReadOnly;
                Composes();
                Repaint();
                return 1;
            case Em.SetMargins:
                const int Left = 1, Right = 2;
                (int leftBefore, int rightBefore) = (left, right);
                left = (w & Left) != 0 ? (int)(l & 0xFFFF) - OwnMargin : left;
                right = (w & Right) != 0 ? (int)((l >> 16) & 0xFFFF) - OwnMargin : right;
                given = given is { } own ? own with { Left = own.Left + left - leftBefore, Right = own.Right - right + rightBefore } : null;
                // Lines in a rectangle of the program's stay broken where they are.
                Changed(told: false, isLaid: given is not null);
                return 0;
            case Em.GetMargins:
                return WindowKeeper.Pair(left + OwnMargin, right + OwnMargin);
            case Em.SetCueBanner:
                cue = l == 0 ? string.Empty : new string((char*)l);
                Repaint();
                return IsMultiline ? 0 : 1;
            default:
                return null;
        }
    }

    /// <summary>Where a character is drawn, from the client area's corner; none past the text.</summary>
    protected Point? PlaceOf(int character)
    {
        if (character < 0 || character >= Text.Length)
        {
            return null;
        }
        int line = LineOf(character);
        (int Start, int Length) held = Lines[line];
        return new Point(LeftOf(held) + CaretIn(held, character - held.Start), TopOf(line) - Lowered);
    }

    /// <summary>The character nearest to a point and its line, whole: what a program is told of a plain box is cut to 16 bits each.</summary>
    protected (int Character, int Line) CharacterAt(Point point)
    {
        int line = LineAt(point.Y);
        return (NearestIn(line, point.X).At, line);
    }

    /// <summary>Its own ground, where its holder names none, is a window's, greyed or not: so a greyed combo box's stays white.</summary>
    protected virtual GdiBrush Ground(DeviceContext context) => Ground(context, ReadOnly || !Window.IsEnabled ? Wm.ColorStatic : Wm.ColorEdit, SystemColor.Window);

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context));
        bool isCue = Text.Length == 0 && cue.Length > 0 && composed.Text.Length == 0;
        SKColor color = isCue || !Window.IsEnabled ? SystemColors.Of(SystemColor.GrayText) : context.State.TextColor;
        string text = isCue ? cue : Shown;
        bool chosen = !isCue && end > start && (Desk.Focus == Window.Handle || Window.Has(EditStyle.KeepsChosen));
        context.ClipTo(given is { } own ? own : IsMultiline ? new Rect(Origin.X, 0, Client.Width - Origin.X, Client.Height) : Client);
        for (int i = first; i < (isCue ? 1 : Lines.Count); i++)
        {
            (int Start, int Length) line = isCue ? (0, cue.Length) : Lines[i];
            (int x, int y) = (isCue ? Origin.X + left : LeftOf(line), TopOf(i));
            if (y >= Client.Height)
            {
                break;
            }
            bool composes = !isCue && composed.Text.Length > 0 && i == CaretLine;
            if (!isCue && !composes && ReachesOf(line) is { } reaches)
            {
                Turned(context, line, reaches, x, y, chosen ? (start - line.Start, end - line.Start) : (0, 0), color);
                continue;
            }
            (int typesAt, int goesOnAt) = composes ? GivesWay(line) : (line.Length, line.Length);
            Row(line, 0, typesAt, x, y);
            if (composes)
            {
                // What is composed stands where one types, underlined, and moves what is behind it on.
                int from = x + Along(line, typesAt), wide = Face.Width(composed.Text, kerned: true);
                Put(composed.Text, from, y, color);
                context.Fill(new Rect(from, y + Face.Ascent + 1, from + wide, y + Face.Ascent + 2), color);
                Row(line, goesOnAt, line.Length, from + wide - Along(line, goesOnAt), y);
            }
        }

        // Some of a line's characters, those chosen in their own colors; each run between tabs by itself.
        void Row((int Start, int Length) line, int from, int to, int x, int y)
        {
            while (from < to)
            {
                bool isChosen = chosen && line.Start + from >= start && line.Start + from < end;
                int stops = !chosen ? to : isChosen ? end - line.Start : line.Start + from < start ? start - line.Start : to;
                int next = Math.Min(to, stops);
                int tab = isCue ? -1 : text.AsSpan(line.Start + from, next - from).IndexOf('\t');
                next = tab == 0 ? from + 1 : tab > 0 ? from + tab : next;
                int at = x + (isCue ? 0 : Along(line, from));
                if (isChosen)
                {
                    context.Fill(new Rect(at, y, x + Along(line, next), y + Face.Height), SystemColors.Of(SystemColor.Highlight));
                }
                if (tab != 0)
                {
                    Put(text.AsSpan(line.Start + from, next - from), at, y, isChosen ? SystemColors.Of(SystemColor.HighlightText) : color);
                }
                from = next;
            }
        }

        void Put(ReadOnlySpan<char> text, int x, int y, SKColor color) => Write(context, text.ToString(),
            new Rect(x, y, x + 1, y + Face.Height), TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.NoClip | TextFormat.ExpandTabs | (FromRight ? TextFormat.FromRight : 0), color);
    }
}
