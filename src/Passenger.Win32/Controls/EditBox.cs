using SkiaSharp;

namespace Passenger.Win32;

/// <summary>An edit box: its text in lines, what of it is chosen, and how it is shown.</summary>
internal unsafe class EditBox(Window window) : SystemControl(window)
{
    /// <summary>The room round the text: before a single line, and round several.</summary>
    private const int Before = 1, Around = 4;

    /// <summary>What a line past the last is told as: a word of 32 bits, not as long as a message's answer.</summary>
    private static readonly nint NoLine = unchecked((nint)0xFFFFFFFF);

    private const char Backspace = '\b';

    private const uint FootColor = 0xFF838383, SideColor = 0xFFECECEC, InnerColor = 0xFFFEFEFE;

    private int start;
    private int end;
    private int left;
    private int right;
    private int first;
    private char password = window.Has(EditStyle.Password) ? Face.Dot : default;
    private int most = 30000;
    private bool modified;
    private string cue = string.Empty;
    private List<(int Start, int Length)>? lines;

    protected bool ReadOnly { get; private set; } = window.Has(EditStyle.ReadOnly);

    protected bool IsMultiline => Window.Has(EditStyle.Multiline);

    /// <summary>Where its words begin: one within another control, with no edge of its own, at its very side.</summary>
    protected virtual Point Origin => IsMultiline ? new Point(Around, Before) : new Point(Edge is null && !Window.Has(Style.Border) ? 0 : Before, 0);

    protected override ControlEdge? Edge => !Window.HasExtended(ExtendedStyle.ClientEdge) ? null : Window.IsEnabled ? new ControlEdge(SideColor, InnerColor, FootColor) : new ControlEdge(SideColor, 0xFFFBFBFB, 0xFFEDEDED);

    /// <summary>A single line in a box of its own lies one row lower than it says.</summary>
    private int Lowered => !IsMultiline && (Window.HasExtended(ExtendedStyle.ClientEdge) || Window.Has(Style.Border)) ? 1 : 0;

    private string Text => Window.Text;

    /// <summary>Its text's lines as it shows them: broken at each line break, and where several lines wrap, at words.</summary>
    private List<(int Start, int Length)> Lines => lines ??= Broken();

    private List<(int Start, int Length)> Broken()
    {
        List<(int, int)> made = [];
        bool wraps = IsMultiline && !Window.Has(EditStyle.AutoScrollAcross) && !Window.Has(Style.HorizontalScroll);
        int room = Math.Max(1, Client.Width - Origin.X - Math.Max(Origin.X, right));
        int from = 0;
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
            if (ends < 0)
            {
                return made;
            }
            from += length + (Text.AsSpan(from + length).StartsWith("\r\n") ? 2 : 1);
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

    private void Changed(bool told)
    {
        (lines, start, end) = (null, Math.Min(start, Text.Length), Math.Min(end, Text.Length));
        first = Math.Min(first, Lines.Count - 1);
        Bars();
        Repaint();
        if (told)
        {
            Tell(EditStyle.Updated);
            Tell(EditStyle.Changed);
        }
    }

    /// <summary>Whether its scroll bars stay where it needs none.</summary>
    protected virtual bool KeepsBars => true;

    /// <summary>The scroll bars its style gives it.</summary>
    private void Bars()
    {
        if (IsMultiline && Window.Has(Style.VerticalScroll))
        {
            Scrolls(upright: true, Lines.Count, Math.Max(1, (Client.Height - Origin.Y) / Math.Max(1, Face.Height)), first, KeepsBars);
        }
        if (IsMultiline && Window.Has(Style.HorizontalScroll))
        {
            Scrolls(upright: false, Lines.Max(line => Face.Width(Text.AsSpan(line.Start, line.Length), kerned: true)), Math.Max(1, Client.Width - Origin.X), 0, KeepsBars);
        }
    }

    protected override void FontChanged() => Changed(told: false);

    private int LineOf(int character)
    {
        int found = Lines.FindLastIndex(line => line.Start <= character);
        return Math.Max(0, found);
    }

    /// <summary>Where a line's text begins across, as its alignment has it.</summary>
    private int LeftOf((int Start, int Length) line)
    {
        int room = Client.Width - Origin.X - Before - left - right;
        int width = Face.Width(Shown.AsSpan(line.Start, line.Length), kerned: true);
        return Origin.X + left + ((Window.Style & EditStyle.AlignMask) switch { EditStyle.Center => Math.Max(0, (room - width) / 2), EditStyle.Right => Math.Max(0, room - width), _ => 0 });
    }

    private string Shown => password == 0 ? Text : new string(password, Text.Length);

    private void Select(int from, int to)
    {
        if (from < 0)
        {
            start = end;
        }
        else
        {
            int last = to < 0 ? Text.Length : Math.Min(to, Text.Length);
            (start, end) = (Math.Min(from, last), Math.Max(Math.Min(from, Text.Length), last));
        }
        Repaint();
    }

    /// <summary>Text put in place of what is chosen, the caret after it.</summary>
    private void Replace(string text)
    {
        Window.Text = Text[..start] + text + Text[end..];
        start = end = start + text.Length;
        Changed(told: true);
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.SetText:
                DefaultProcedure.Answer(Window, message, w, l);
                (start, end, first) = (0, 0, 0);
                Changed(told: true);
                return 1;
            case Wm.Size:
                Changed(told: false);
                return 0;
            case Wm.Char when !ReadOnly && Window.IsEnabled:
                Type((char)w);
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
                return WindowKeeper.Pair(start, end);
            case Em.SetSel:
                Select((int)w, (int)l);
                return 1;
            case Em.ReplaceSel:
                Replace(l == 0 ? string.Empty : new string((char*)l));
                return 0;
            case Em.GetRect:
                *(Rect*)l = new Rect(Origin.X + left, Origin.Y, Client.Width - Before - right, Client.Height);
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
                return asked < Lines.Count ? Lines[asked].Start : NoLine;
            case Em.LineLength:
                return Lines[LineOf((int)w == -1 ? start : (int)w)].Length;
            case Em.LineFromChar:
                return LineOf((int)w == -1 ? start : (int)w);
            case Em.GetFirstVisibleLine:
                return IsMultiline ? first : 0;
            case Em.LineScroll:
                first = Math.Clamp(first + (int)l, 0, Lines.Count - 1);
                Bars();
                Repaint();
                return IsMultiline ? 1 : 0;
            case Em.PosFromChar:
                return PlaceOf((int)w) is { } place ? WindowKeeper.Pair(place.X, place.Y) : -1;
            case Em.CharFromPos:
                (int character, int line) = CharacterAt(new Point((short)l, (short)(l >> 16)));
                return WindowKeeper.Pair(character, line);
            case Em.LimitText:
                most = w == 0 ? int.MaxValue : (int)w;
                return 0;
            case Em.GetLimitText:
                return most;
            case Em.SetPasswordChar:
                password = (char)w;
                Repaint();
                return 0;
            case Em.GetPasswordChar:
                return password;
            case Em.SetReadOnly:
                ReadOnly = w != 0;
                Window.Style = ReadOnly ? Window.Style | EditStyle.ReadOnly : Window.Style & ~EditStyle.ReadOnly;
                Repaint();
                return 1;
            case Em.SetMargins:
                const int Left = 1, Right = 2;
                left = (w & Left) != 0 ? (int)(l & 0xFFFF) : left;
                right = (w & Right) != 0 ? (int)((l >> 16) & 0xFFFF) : right;
                Changed(told: false);
                return 0;
            case Em.GetMargins:
                return WindowKeeper.Pair(left, right);
            case Em.SetCueBanner:
                cue = l == 0 ? string.Empty : new string((char*)l);
                Repaint();
                return IsMultiline ? 0 : 1;
            case Em.CanUndo or Em.Undo or Em.EmptyUndoBuffer or Em.ScrollCaret:
                // Nothing is typed here, so there is nothing to take back, and the caret is always in sight.
                return 0;
            default:
                return null;
        }
    }

    private void Type(char typed)
    {
        if (typed == Backspace && start == end)
        {
            start = Math.Max(0, start - 1);
        }
        if (typed == Backspace || (!char.IsControl(typed) && Text.Length - (end - start) < most))
        {
            modified = true;
            Replace(typed == Backspace ? string.Empty : typed.ToString());
        }
    }

    /// <summary>Where a character is drawn, from the client area's corner; none past the text.</summary>
    private Point? PlaceOf(int character)
    {
        if (character < 0 || character >= Text.Length)
        {
            return null;
        }
        int line = LineOf(character);
        (int Start, int Length) held = Lines[line];
        return new Point(LeftOf(held) + Face.Width(Shown.AsSpan(held.Start, Math.Min(character - held.Start, held.Length)), kerned: true), Origin.Y + ((line - first) * Face.Height));
    }

    private (int Character, int Line) CharacterAt(Point point)
    {
        int line = Math.Clamp(first + ((point.Y - Origin.Y) / Math.Max(1, Face.Height)), 0, Lines.Count - 1);
        (int from, int length) = Lines[line];
        int x = LeftOf(Lines[line]);
        for (int at = 0; at < length; at++)
        {
            int width = Face.Advance(Shown[from + at]);
            if (point.X < x + (width / 2))
            {
                return (from + at, line);
            }
            x += width;
        }
        return (from + length, line);
    }

    protected virtual GdiBrush Ground(DeviceContext context) => Ground(context, ReadOnly || !Window.IsEnabled ? Wm.ColorStatic : Wm.ColorEdit, ReadOnly || !Window.IsEnabled ? SystemColor.ButtonFace : SystemColor.Window);

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context));
        bool isCue = Text.Length == 0 && cue.Length > 0;
        SKColor color = isCue || !Window.IsEnabled ? SystemColors.Of(SystemColor.GrayText) : context.State.TextColor;
        string text = isCue ? cue : Shown;
        bool chosen = end > start && Desk.Focus == Window.Handle;
        context.ClipTo(IsMultiline ? new Rect(Origin.X, 0, Client.Width - Origin.X, Client.Height) : Client);
        for (int i = first; i < (isCue ? 1 : Lines.Count); i++)
        {
            (int Start, int Length) line = isCue ? (0, cue.Length) : Lines[i];
            (int x, int y) = (isCue ? Origin.X + left : LeftOf(line), Origin.Y + Lowered + ((i - first) * Face.Height));
            if (y >= Client.Height)
            {
                break;
            }
            ReadOnlySpan<char> shown = text.AsSpan(line.Start, line.Length);
            Put(shown, x, y, color);
            (int from, int to) = (Math.Clamp(start - line.Start, 0, line.Length), Math.Clamp(end - line.Start, 0, line.Length));
            if (chosen && to > from)
            {
                int at = x + Face.Width(shown[..from], kerned: true);
                context.Fill(new Rect(at, y, at + Face.Width(shown[from..to], kerned: true), y + Face.Height), SystemColors.Of(SystemColor.Highlight));
                Put(shown[from..to], at, y, SystemColors.Of(SystemColor.HighlightText));
            }
        }

        void Put(ReadOnlySpan<char> text, int x, int y, SKColor color) => Write(context, text.ToString(),
            new Rect(x, y, x + 1, y + Face.Height), TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.NoClip | TextFormat.ExpandTabs, color);
    }
}
