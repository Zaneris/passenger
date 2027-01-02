using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A rich edit box: a text box whose letters have looks of their own and whose paragraphs stand as they are told, which takes back more than one
/// change, reads and writes rich text (RTF), and shows addresses a person can press.</summary>
internal sealed unsafe partial class RichBox(Window window) : EditBox(window)
{
    /// <summary>CHARFORMAT2.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct CharFormat
    {
        public const uint Bold = 0x1, Italic = 0x2, Underlined = 0x4, Struck = 0x8, Protected = 0x10, Link = 0x20, Hidden = 0x100, Below = 0x10000, Above = 0x20000, Back = 0x04000000, CharSetMask = 0x08000000, OffsetMask = 0x10000000, Face = 0x20000000, ColorMask = 0x40000000, SizeMask = 0x80000000, WeightMask = 0x00400000;

        public uint Size, Mask, Effects;
        public int Height, Offset;
        public uint Color;
        public byte CharSet, Pitch;
        public fixed char Name[32];
        public ushort Weight;
        public short Spacing;
        public uint BackColor;
        public uint Language, Reserved;
        public short Style;
        public ushort Kerning;
        public byte Underline, Animation, Author, Unused;
    }

    /// <summary>PARAFORMAT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ParagraphFormat
    {
        public const uint StartMask = 0x1, EndMask = 0x2, OffsetMask = 0x4, SideMask = 0x8, TabsMask = 0x10, BulletMask = 0x20, MoreMask = 0x80000000;
        public const int MostTabs = 32;

        public uint Size, Mask;
        public ushort Numbering, Effects;
        public int Start, End, Offset;
        public ushort Side;
        public short Tabs;
        public fixed int Tab[MostTabs];
    }

    /// <summary>What its holder is told, or asked: of the choice (SELCHANGE), of what is protected (ENPROTECTED) and of a link (ENLINK).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Choosing
    {
        public Notice Told;
        public int First, Last;
        public ushort Kind;
    }

    /// <summary>Its header packs what comes after the notice (richedit.h).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Asking
    {
        public Notice Told;
        public uint Message;
        public nint W, L;
        public int First, Last;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Needing
    {
        public Notice Told;
        public Rect Room;
    }

    private const int Needs = 0x701, Chooses = 0x702, Protects = 0x704, LinkUsed = 0x70B;

    /// <summary>How large its text is shown, and whether its program or the wheel has said so.</summary>
    private (int Over, int Under) zoom = (1, 1);
    private bool isZoomed;
    private int language = 0x82, detects;

    /// <summary>What it says of its margins, in which nothing of its text stands otherwise.</summary>
    private (int Left, int Right) margins = (1, 1);
    private SKColor? ground;
    private uint events;
    private int options = (int)window.Style & AsStyle;

    /// <summary>The options that are its style's too, and all that it knows.</summary>
    private const int AsStyle = 0x40 | 0x100 | 0x1000 | 0x8000 | 0x400000, Known = 0x14C99C1;
    private const int ReadAlone = (int)EditStyle.ReadOnly;
    private bool hidesSelection = !window.Has(EditStyle.KeepsChosen);
    private bool detectsLinks;
    private IReadOnlyList<(int From, int To)> links = [];

    /// <summary>Whether something in the text is hidden, or was: a box without any asks nothing of it.</summary>
    private bool holdsUnseen;

    /// <summary>What it last told of: the choice, the room it needs and the line it began at.</summary>
    private (int, int) toldChoice;
    private (int, int) toldNeed;
    private int toldFirst;

    private string? Composing => Composed;

    protected override ControlEdge? Edge => null;

    protected override bool HasMenu => false;

    protected override bool KeepsWheel => true;

    /// <summary>They go where it needs none, unless its style keeps them (ES_DISABLENOSCROLL).</summary>
    protected override bool KeepsBars => Window.Has(0x2000);

    protected override GdiBrush Ground(DeviceContext context)
    {
        context.State.TextColor = SystemColors.Of(SystemColor.WindowText);
        return new GdiBrush(ground ?? SystemColors.Of(SystemColor.Window));
    }

    /// <summary>The font it is given is all its text's, in no color of its own.</summary>
    protected override void FontChanged()
    {
        const int TwipsAnInch = 1440, Dots = 96;
        if (Handles.Of<GdiFont>(FontHandle) is { } font)
        {
            FontDescribed asked = font.Described;
            int height = asked.Height < 0 ? -asked.Height : Math.Max(1, asked.Height == 0 ? font.Face.Height : asked.Height);
            own = new Look(new string(asked.Name), height * TwipsAnInch / Dots) { IsBold = asked.Weight >= Face.Bold, IsItalic = asked.Italic != 0, IsUnderlined = asked.Underline != 0, IsStruck = asked.StrikeOut != 0 };
        }
        looks.Change(0, Text.Length + 1, look => own with { Back = look.Back, IsProtected = look.IsProtected, IsHidden = look.IsHidden, Address = look.Address });
        base.FontChanged();
    }

    private bool isTelling;

    /// <summary>What the program changes as it hears of a change isn't told it.</summary>
    protected override void TellChange()
    {
        if (isTelling)
        {
            return;
        }
        if (drags is { CameBack: false })
        {
            owesChange = true;
            return;
        }
        isTelling = true;
        try
        {
            base.TellChange();
        }
        finally
        {
            isTelling = false;
        }
    }

    /// <summary>A change is done: its holder is told what room it needs now, whether it was scrolled and what is chosen, before of the change itself.</summary>
    protected override void Telling()
    {
        const uint HearsNeeds = 0x40000;
        if (settles is var (from, to))
        {
            (anchor, caret, settles) = (from, to, null);
        }
        if ((events & HearsNeeds) != 0 && Needed() is var need && need != toldNeed)
        {
            toldNeed = need;
            Needing told = new() { Told = new Notice { From = Window.Handle, Id = Window.Id, What = Needs }, Room = new Rect(0, 0, Client.Width, need.High) };
            Desk.Tell(Window, Wm.Notify, Window.Id, (nint)(&told));
        }
        TellChoice();
    }

    /// <summary>Tells whether it was scrolled, and then what is chosen, where either is another than it told last.</summary>
    private void TellChoice()
    {
        const uint HearsScrolling = 0x4, HearsChoice = 0x80000;
        if (first != toldFirst)
        {
            toldFirst = first;
            if ((events & HearsScrolling) != 0)
            {
                Tell(EditStyle.ScrolledDown);
            }
        }
        if ((start, end) == toldChoice)
        {
            return;
        }
        (toldChoice, next) = ((start, end), null);
        if ((events & HearsChoice) != 0)
        {
            Choosing told = new() { Told = new Notice { From = Window.Handle, Id = Window.Id, What = Chooses }, First = start, Last = end, Kind = end > start ? (ushort)1 : (ushort)0 };
            Desk.Tell(Window, Wm.Notify, Window.Id, (nint)(&told));
        }
    }

    protected override bool IsUnseen(int at) => holdsUnseen && looks.At(at).IsHidden;

    protected override void Moved()
    {
        Widen();
        base.Moved();
        TellChoice();
    }

    protected override void Select(int from, int to)
    {
        base.Select(from, to);
        Reveal();
        TellChoice();
    }

    /// <summary>What a program writes where the box has not the keys scrolls it only where it shows what is chosen all the same, or as it is asked to.</summary>
    protected override void Reveal()
    {
        if (isAsked || Desk.Focus == Window.Handle || !hidesSelection)
        {
            base.Reveal();
        }
    }

    private bool isAsked;

    /// <summary>All of its text is another, nothing of it chosen or to be taken back.</summary>
    private void SetAll(Piece all, bool told = true)
    {
        int before = Text.Length;
        (first, across, anchor, caret, goesOn, settles, next) = (0, 0, 0, 0, false, null, null);
        done.Clear();
        undone.Clear();
        // Cleared as the program hears of a change, what is chosen is told with that, after the room it needs.
        if (!isTelling)
        {
            Telling(needs: false);
        }
        Window.Text = all.Text;
        brought = (all.Looks, all.Stances);
        Edited(0, before, all.Text.Length);
        // The text's end is what an empty paragraph there, or all of an empty text, goes by.
        (Look look, Stance stance) = (all.Looks is [.., var run] ? run.Has : own, ParagraphOf(Text.Length) < Text.Length ? stances.At(Text.Length - 1) : all.Stances is [.., var stand] ? stand.Has : Unsaid);
        looks.Change(Text.Length, Text.Length + 1, _ => look);
        stances.Change(Text.Length, Text.Length + 1, _ => stance);
        modified = false;
        Changed(told);
    }

    private void Telling(bool needs)
    {
        (int, int) kept = toldNeed;
        toldNeed = needs ? kept : Needed();
        Telling();
        toldNeed = kept;
    }

    /// <summary>What it is given with each paragraph ended as its own are: a break a plain text box only shows, two returns and a line feed, is nothing to it, and U+2028 a line's end within a paragraph.</summary>
    private static string Broken(string given)
    {
        StringBuilder broken = new(given.Length);
        for (int at = 0; at < given.Length; at++)
        {
            if (given.AsSpan(at).StartsWith("\r\r\n"))
            {
                at += 2;
                continue;
            }
            at += given.AsSpan(at).StartsWith("\r\n") ? 1 : 0;
            broken.Append(given[at] switch { '\r' or '\u2029' => '\n', '\u2028' => '\v', _ => given[at] });
        }
        return broken.ToString();
    }

    private Piece PlainOf(string text)
    {
        text = Broken(text).TrimEnd('\0');
        return new Piece(text, [(text.Length, own)], [(text.Length, Unsaid)]);
    }

    /// <summary>Its words as those of any window, each line ended as in a text box.</summary>
    private string Worded => Text.Replace("\n", "\r\n", StringComparison.Ordinal);

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Em.StreamIn:
                const int Chosen = 0x8000;
                (string given, bool isRich) = RichStream.Read(l, (int)w);
                Piece read = isRich ? OfRich(RichText.Read(given, own, Unsaid)) : PlainOf(given);
                if ((w & Chosen) != 0)
                {
                    brought = isRich ? (read.Looks, Standing(read)) : null;
                    Put(read.Text, Unknown);
                }
                else
                {
                    zoom = isRich ? (1, 1) : zoom;
                    isZoomed &= !isRich;
                    SetAll(read);
                    modified = isRich;
                }
                return Text.Length;
            case Em.StreamOut:
                const int AsRich = 2;
                (int from, int to) = (w & 0x8000) != 0 ? (start, end) : (0, Text.Length);
                if ((w & 0x8000) != 0 && from == to)
                {
                    return 0;
                }
                return RichStream.Write(l, (int)w, (w & AsRich) != 0 ? RichText.Write(Text[from..to], [.. looks.Between(from, to)], [.. stances.Between(from, to + 1)], from, isWhole: (w & 0x8000) == 0, Unsaid) : Text[from..to].Replace("\n", "\r\n", StringComparison.Ordinal));
            case Wm.Create:
                TakeDrops();
                if (Text.Length == 0)
                {
                    return base.Answer(message, w, l);
                }
                // The name it is made with is its first text, whose looks nobody has told it yet.
                string named = Text;
                Window.Text = string.Empty;
                SetAll(PlainOf(named), told: false);
                return 0;
            case Wm.SetText:
                SetAll(PlainOf(l == 0 ? string.Empty : new string((char*)l)));
                return 1;
            case Em.ReplaceSel:
                isSilent = w == 0;
                Put(l == 0 ? string.Empty : new string((char*)l), Unknown);
                return 0;
            case Em.GetTextLengthEx:
                return LengthBy(((int*)w)[0], ((int*)w)[1]);
            case Wm.VerticalScroll:
                _ = base.Answer(message, w, l);
                return 0;
            case Em.GetScrollPos:
                *(Point*)l = new Point(across, Origin.Y - TopOf(0));
                return 1;
            case Em.SetScrollPos:
                int shown = 0;
                for (int down = ((Point*)l)->Y; shown < Lines.Count - 1 && down >= HeightOf(shown); shown++)
                {
                    down -= HeightOf(shown);
                }
                ScrollTo(shown);
                return 1;
            case Wm.GetTextLength:
                return Worded.Length;
            case Wm.GetText:
                return Strings.Put(Worded, (char*)l, (int)w);
            case Em.GetTextEx:
                const int WithLineFeeds = 1, OfChoice = 2;
                (int room, int which) = (((int*)w)[0] / sizeof(char), ((int*)w)[1]);
                string wanted = (which & OfChoice) != 0 ? Text[start..end] : Text;
                string broken = wanted.Replace("\n", (which & WithLineFeeds) != 0 ? "\r\n" : "\r", StringComparison.Ordinal);
                // A line's end is given whole or not at all.
                return Strings.Put(room > 1 && room <= broken.Length && broken[room - 1] == '\n' ? broken[..(room - 2)] : broken, (char*)l, room);
            case Em.GetTextRange:
                (int begins, int ends) = (((int*)l)[0], ((int*)l)[1]);
                ends = ends < 0 ? Text.Length : Math.Min(ends, Text.Length);
                return Strings.Put(Text[Math.Min(begins, ends)..ends], *(char**)(l + 8), ends - begins + 1);
            case Em.FindText or Em.FindTextWide or Em.FindTextIn or Em.FindTextInWide:
                (int found, int foundTo) = Find(*(char**)(l + 8) is var sought && sought != null ? new string(sought) : string.Empty, ((int*)l)[0], ((int*)l)[1], (int)w);
                if (message is Em.FindTextIn or Em.FindTextInWide)
                {
                    (((int*)l)[4], ((int*)l)[5]) = (found, foundTo);
                }
                return found;
            case Em.GetSel when end > ushort.MaxValue:
                _ = base.Answer(message, w, l);
                return -1;
            case Em.ExGetSel:
                (((int*)l)[0], ((int*)l)[1]) = (start, end);
                return 0;
            case Em.ExSetSel:
                Select(((int*)l)[0], ((int*)l)[1]);
                return Math.Min(((int*)l)[1], Text.Length);
            case Em.LineIndex when (int)w >= Lines.Count:
                return -1;
            case Em.LineLength when (int)w > Text.Length:
                return 0;
            case Em.ExLineFromChar:
                return base.Answer(Em.LineFromChar, l, 0);
            case Em.ExLimitText or Em.LimitText:
                const int MostAtFirst = 65536;
                nint most = message == Em.LimitText ? w : l;
                return base.Answer(Em.LimitText, most == 0 ? MostAtFirst : most, 0);
            case Em.PosFromChar:
                // The place asked for first, the character after it, as a rich edit box takes it; the end of the text has one too.
                int asked = (int)Math.Clamp(l, 0, Text.Length), line = LineOf(asked);
                *(Point*)w = new Point(LeftOf(Lines[line]) + LeftIn(Lines[line], asked - Lines[line].Start), TopOf(line));
                return 0;
            case Em.CharFromPos:
                return CharacterAt(Beside(*(Point*)l)).Character;
            case Em.SetBackColor:
                uint before = Contexts.ReferenceOf(ground ?? SystemColors.Of(SystemColor.Window));
                ground = w != 0 ? null : Contexts.ColorOf((uint)l);
                Repaint();
                return (nint)before;
            case Em.SetCharFormat:
                return Set((int)w, (CharFormat*)l);
            case Em.GetCharFormat:
                Tell((int)w, (CharFormat*)l);
                return 1;
            case Em.SetParaFormat:
                return Set((ParagraphFormat*)l) ? 1 : 0;
            case Em.GetParaFormat:
                Tell((ParagraphFormat*)l);
                return 1;
            case Em.SetEventMask:
                uint heard = events;
                events = (uint)l;
                return (nint)heard;
            case Em.GetEventMask:
                return (nint)events;
            case Em.SetOptions:
                int had = options | (ReadOnly ? ReadAlone : 0);
                options = (int)w switch { 2 => had | (int)l, 3 => had & (int)l, 4 => had ^ (int)l, _ => (int)l } & Known;
                if (ReadOnly != ((options & ReadAlone) != 0))
                {
                    base.Answer(Em.SetReadOnly, options & ReadAlone, 0);
                }
                return Answer(Em.GetOptions, 0, 0);
            case Em.SetMargins:
                const int Left = 1, Right = 2;
                margins = ((w & Left) != 0 ? (int)(l & 0xFFFF) : margins.Left, (w & Right) != 0 ? (int)((l >> 16) & 0xFFFF) : margins.Right);
                return 0;
            case Em.GetMargins:
                return WindowKeeper.Pair(margins.Left, margins.Right);
            case Em.GetOptions:
                return (options & ~ReadAlone) | (ReadOnly ? ReadAlone : 0);
            case Em.ScrollCaret:
                isAsked = true;
                Reveal();
                isAsked = false;
                TellChoice();
                return 1;
            case Em.HideSelection:
                hidesSelection = w != 0;
                Repaint();
                return 0;
            case Em.AutoUrlDetect:
                detects = (int)w;
                detectsLinks = w != 0;
                links = detectsLinks ? Apart(RichLinks.In(Text)) : [];
                Repaint();
                return 0;
            case Em.GetAutoUrlDetect:
                return detects;
            case Em.CanUndo:
                return done.Count > 0 ? 1 : 0;
            case Em.CanRedo:
                return undone.Count > 0 ? 1 : 0;
            case Em.GetUndoName:
                return done.TryPeek(out Step? last) ? last.Name : 0;
            case Em.GetRedoName:
                return undone.TryPeek(out Step? following) ? following.Name : 0;
            case Em.Redo:
                return Redo() ? 1 : 0;
            case Em.EmptyUndoBuffer:
                done.Clear();
                undone.Clear();
                return 0;
            case Em.StopGroupTyping:
                goesOn = false;
                return 0;
            case Em.CanPaste:
                return CanPaste((uint)w) ? 1 : 0;
            case Em.PasteSpecial when CanPaste((uint)w):
                pastesPlain = w is ClipFormat.Text or ClipFormat.UnicodeText;
                try
                {
                    Answer(Wm.Paste, 0, 0);
                }
                finally
                {
                    pastesPlain = false;
                }
                return 0;
            case Em.PasteSpecial:
                return 0;
            case Em.SelectionType:
                const int OfText = 1, OfSeveral = 4;
                return end == start ? 0 : end > start + 1 ? OfText | OfSeveral : OfText;
            case Em.SetOleCallback:
                AskOf(l);
                return 1;
            case Wm.Destroy:
                LeaveDrops();
                return base.Answer(message, w, l);
            case Em.SetLangOptions:
                language = (int)l & 0x7FFF;
                return 1;
            case Em.GetLangOptions:
                return language;
            case Em.SetZoom:
                return Zoom((int)w, (int)l) ? 1 : 0;
            case Em.GetZoom:
                (*(int*)w, *(int*)l) = isZoomed ? zoom : (0, 0);
                return 1;
            case Wm.MouseWheel when (w & WithControl) != 0:
                TurnZoom((short)(w >> 16));
                return 0;
            case Em.SetTargetDevice:
                return 1;
            case Em.GetOleInterface:
                return 0;
            case Wm.KeyDown when IsTaken((int)w):
                return 0;
            case Wm.Char when w < ' ' && w != Tab:
                // Its key did it already, or it does nothing.
                return 0;
            case Wm.Paste:
                name = Pasting;
                nint? pasted = base.Answer(message, w, l);
                name = Unknown;
                return pasted;
            case Wm.Cut:
                name = Cutting;
                nint? cut = base.Answer(message, w, l);
                name = Unknown;
                return cut;
            case Wm.Clear:
                // By itself it is called nothing, and as the second half of a cut that.
                if (!ReadOnly && start < end && !IsRefused())
                {
                    Put(string.Empty, name);
                    goesOn = false;
                }
                return 0;
            case Wm.LeftButtonDown when Uses(message, w, l, new Point((short)l, (short)(l >> 16))):
                return 0;
            case Wm.LeftButtonDown when IsThird(new Point((short)l, (short)(l >> 16))):
                return 0;
            case Wm.LeftButtonDown when InputCalls.GetKeyState(VirtualKey.Shift) >= 0 && IsOnChosen(new Point((short)l, (short)(l >> 16))):
                Hold(new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.MouseMove when held is not null:
                Pull(new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.LeftButtonUp when held is { } pressed:
                Release(pressed);
                return 0;
            case Wm.CaptureChanged:
                held = null;
                return base.Answer(message, w, l);
            case Wm.LeftButtonDoubleClick:
                doubled = Ticks.Now;
                return base.Answer(message, w, l);
            case Wm.SetCursor when (short)l == Hit.Client && Uses(message, w, l, new Point(KeysNow.At.X - Window.ClientCorner.X, KeysNow.At.Y - Window.ClientCorner.Y)):
                return 1;
            case Wm.SetCursor when (short)l == Hit.Client && IsOnChosen(new Point(KeysNow.At.X - Window.ClientCorner.X, KeysNow.At.Y - Window.ClientCorner.Y)):
                InputCalls.SetCursor(InputCalls.LoadCursorW(0, InputCalls.Arrow));
                return 1;
            default:
                return base.Answer(message, w, l);
        }
    }

    /// <summary>Where words stand between two places and where they end, sought forward or, from the later one, backward; -1 where nowhere. What is drawn long or written above and below
    /// letters in Arabic and Hebrew is passed over, and an alef is one with a hamza, but where the search says it matters.</summary>
    private (int From, int To) Find(string words, int from, int to, int how)
    {
        const int Down = 1, WholeWord = 2, MatchCase = 4, MarksMatter = 0x20000000, StretchMatters = 0x40000000;
        bool isForward = (how & Down) != 0;
        (from, to) = (from < 0 || from > Text.Length ? Text.Length : from, to < 0 || to > Text.Length ? Text.Length : to);
        (int low, int high) = (Math.Min(from, to), Math.Max(from, to));
        for (int at = isForward ? low : high - 1; words.Length > 0 && at >= low && at < high; at += isForward ? 1 : -1)
        {
            if (Ends(at) is { } ends && ((how & WholeWord) == 0 || ((at == 0 || !IsOfWord(Text[at - 1])) && (ends == Text.Length || !IsOfWord(Text[ends])))))
            {
                return (at, ends);
            }
        }
        return (-1, -1);

        int? Ends(int at)
        {
            for (int i = 0; i < words.Length; at++)
            {
                if (at >= high)
                {
                    return null;
                }
                if (Alike(Text[at], words[i]))
                {
                    i++;
                }
                else if (i == 0 || !IsPassed(Text[at]))
                {
                    return null;
                }
            }
            return at;
        }

        bool Alike(char one, char other)
        {
            (one, other) = how < 0 ? (one, other) : (Plain(one), Plain(other));
            return one == other || ((how & MatchCase) == 0 && char.ToUpperInvariant(one) == char.ToUpperInvariant(other));
        }

        bool IsPassed(char letter) => letter == '\u0640' ? (how & StretchMatters) == 0 : letter is (>= '\u064B' and <= '\u0652') or (>= '\u0591' and <= '\u05BD') or '\u05BF' or '\u05C1' or '\u05C2' && (how & MarksMatter) == 0;

        static char Plain(char letter) => letter is '\u0622' or '\u0623' or '\u0625' ? '\u0627' : letter;

        static bool IsOfWord(char letter) => char.IsLetterOrDigit(letter) || char.GetUnicodeCategory(letter) is System.Globalization.UnicodeCategory.NonSpacingMark;
    }

    /// <summary>How the paragraphs of a piece stand where it is put: each by its own end, so what comes after its last goes as the paragraph it is put in.</summary>
    private List<(int Length, Stance Has)> Standing(Piece piece)
    {
        List<(int, Stance)> kept = [];
        int ends = piece.Text.LastIndexOf('\n') + 1, at = 0;
        foreach ((int length, Stance has) in piece.Stances)
        {
            int own = Math.Min(length, ends - at);
            if (own <= 0)
            {
                break;
            }
            kept.Add((own, has));
            at += own;
        }
        kept.Add((piece.Text.Length - at, StanceAt(ParagraphOf(end))));
        return kept;
    }

    private static Piece OfRich(RichText.Of read) => new(read.Text, read.Looks, read.Stances);

    /// <summary>The keys a rich edit box does its work at before what they type comes, which then does nothing more.</summary>
    private bool IsTaken(int key)
    {
        const int A = 'A', Y = 'Y', Z = 'Z', C = 'C', V = 'V', X = 'X', E = 'E', J = 'J', L = 'L', R = 'R';
        bool control = InputCalls.GetKeyState(VirtualKey.Control) < 0, shift = InputCalls.GetKeyState(VirtualKey.Shift) < 0;
        switch (key)
        {
            case A when control && !shift:
                Select(0, -1);
                return true;
            case L when control && shift && !ReadOnly:
                Stand(stance => stance with { HasBullet = !stance.HasBullet });
                return true;
            case E or J or L or R when control && !shift && !ReadOnly:
                int side = key switch { E => Stance.Center, J => Stance.Both, R => Stance.Right, _ => Stance.Left };
                Stand(stance => stance with { Side = side });
                return true;
            case Z when control:
                Undo();
                return true;
            case Y when control:
                Redo();
                return true;
            case C when control:
                Desk.Send(Window, Wm.Copy);
                return true;
            case V when control && !ReadOnly:
                Desk.Send(Window, Wm.Paste);
                return true;
            case X when control && !ReadOnly && end > start:
                Desk.Send(Window, Wm.Cut);
                return true;
            case VirtualKey.Enter when IsMultiline:
                base.Answer(Wm.Char, VirtualKey.Enter, 0);
                return true;
            case VirtualKey.Backspace:
                name = Typing;
                base.Answer(IsMacs(HeldKeys.Command) || IsMacs(HeldKeys.Option) ? Wm.KeyDown : Wm.Char, VirtualKey.Backspace, 0);
                name = Unknown;
                return true;
            case VirtualKey.Delete:
                name = Deleting;
                base.Answer(Wm.KeyDown, key, 0);
                name = Unknown;
                return true;
            default:
                return false;
        }
    }

    private uint doubled;

    /// <summary>A third press soon after a double click chooses the paragraph with its end.</summary>
    private bool IsThird(Point at)
    {
        if (doubled == 0 || Ticks.Now - doubled > ThreadInput.DoubleClickTime)
        {
            return false;
        }
        doubled = 0;
        InputCalls.SetFocus(Window.Handle);
        int from = ParagraphOf(NearestAt(at)), ends = Text.IndexOf('\n', from);
        Select(from, ends < 0 ? Text.Length : ends + 1);
        return true;
    }

    private int NearestAt(Point at) => CharacterAt(at).Character;

    /// <summary>What is chosen out of a link, or into one, takes all of it in.</summary>
    private void Widen()
    {
        if (start == end || (links.Count == 0 && !holdsUnseen))
        {
            return;
        }
        (int from, int to) = (start, end);
        from = LinkAt(from) is var (begins, ends) && to > ends ? begins : from;
        to = LinkAt(to - 1) is var (first, last) && from < first ? last : to;
        (anchor, caret) = caret < anchor ? (to, from) : (from, to);
    }

    /// <summary>The link a character is of, what it says of itself among it.</summary>
    private (int From, int To)? LinkAt(int at) => FieldAt(at) ?? links.Where(link => at >= link.From && at < link.To).Select(link => ((int, int)?)link).FirstOrDefault();

    /// <summary>The same of one that says its address apart from its words.</summary>
    private (int From, int To)? FieldAt(int at)
    {
        const int Far = 4096;
        if (!holdsUnseen || at >= Text.Length || looks.At(at).Address is null)
        {
            return null;
        }
        (int from, int to, bool isHidden) = (-1, -1, false);
        foreach ((int begins, int ends, Look look) in looks.Between(Math.Max(0, at - Far), Math.Min(Text.Length, at + Far)))
        {
            if (look.Address is null || (look.IsHidden && !isHidden) || from < 0)
            {
                if (from >= 0 && at < to)
                {
                    break;
                }
                from = look.Address is null ? -1 : begins;
            }
            (to, isHidden) = (ends, look.IsHidden);
        }
        return (from, to);
    }

    /// <summary>Whether the mouse is on a link and its program does something with that (EN_LINK).</summary>
    private bool Uses(uint message, nint w, nint l, Point at)
    {
        const uint HearsLinks = 0x04000000;
        if ((events & HearsLinks) == 0 || (links.Count == 0 && !holdsUnseen))
        {
            return false;
        }
        int under = NearestAt(at);
        (int From, int To)? used = links.Where(link => under >= link.From && under < link.To).Select(link => ((int, int)?)link).FirstOrDefault();
        if (FieldAt(under) is var (begins, ends))
        {
            // Of one that says its address apart from its words that is told, where it stands hidden.
            used = RichLinks.AddressIn(Text[begins..ends]) is var (first, last) && last > first ? (begins + first, begins + last) : null;
        }
        if (used is var (from, to))
        {
            Asking told = new() { Told = new Notice { From = Window.Handle, Id = Window.Id, What = LinkUsed }, Message = message, W = w, L = l, First = from, Last = to };
            return Desk.Tell(Window, Wm.Notify, Window.Id, (nint)(&told)) != 0;
        }
        return false;
    }

    private nint Set(int which, CharFormat* asked)
    {
        const int OfAll = 4, OfChosen = 1;
        CharFormat format = *asked;
        string font = new(asked->Name);
        Look Into(Look look)
        {
            bool Has(uint effect, bool before) => (format.Mask & effect) != 0 ? (format.Effects & effect) != 0 : before;
            int script = (format.Mask & (CharFormat.Above | CharFormat.Below)) == 0 ? look.Script : (format.Effects & CharFormat.Above) != 0 ? 1 : (format.Effects & CharFormat.Below) != 0 ? -1 : 0;
            bool weighs = format.Size > 92 && (format.Mask & CharFormat.WeightMask) != 0;
            return look with
            {
                Font = (format.Mask & CharFormat.Face) != 0 ? font : look.Font, Size = (format.Mask & CharFormat.SizeMask) != 0 ? format.Height : look.Size,
                IsBold = weighs ? format.Weight >= Face.Bold : Has(CharFormat.Bold, look.IsBold), IsItalic = Has(CharFormat.Italic, look.IsItalic), IsUnderlined = Has(CharFormat.Underlined, look.IsUnderlined), IsStruck = Has(CharFormat.Struck, look.IsStruck),
                Script = script, IsProtected = Has(CharFormat.Protected, look.IsProtected), IsLink = Has(CharFormat.Link, look.IsLink), IsHidden = look.Address is null ? Has(CharFormat.Hidden, look.IsHidden) : look.IsHidden, Raised = (format.Mask & CharFormat.OffsetMask) != 0 ? format.Offset : look.Raised,
                Color = (format.Mask & CharFormat.ColorMask) == 0 ? look.Color : (format.Effects & CharFormat.ColorMask) != 0 ? null : format.Color,
                Back = format.Size <= 92 || (format.Mask & CharFormat.Back) == 0 ? look.Back : (format.Effects & CharFormat.Back) != 0 ? null : format.BackColor,
            };
        }
        holdsUnseen |= (format.Mask & format.Effects & CharFormat.Hidden) != 0;
        if ((which & OfChosen) != 0)
        {
            Dress(Into);
            return 1;
        }
        own = Into(own);
        if ((which & OfAll) != 0 || Text.Length == 0)
        {
            looks.Change(0, Text.Length + 1, Into);
            Changed(told: Text.Length > 0);
        }
        return 1;
    }

    /// <summary>What a link says of itself isn't told as hidden, as Windows tells it as the link's.</summary>
    private static bool IsUnseenAlone(Look look) => look.IsHidden && look.Address is null;

    /// <summary>What all that is chosen has alike, by its mask, or what is typed next has.</summary>
    private void Tell(int which, CharFormat* into)
    {
        const uint Always = 0xF8000000 | CharFormat.Bold | CharFormat.Italic | CharFormat.Underlined | CharFormat.Struck | CharFormat.Protected | CharFormat.Link | CharFormat.Hidden | CharFormat.Above | CharFormat.Below;
        List<Look> all = which == 0 ? [own] : start == end ? [TypingLook] : [.. looks.Between(start, end).Select(run => run.Has)];
        Look look = all[0];
        uint size = into->Size;
        bool isLong = size > 92;
        uint mask = Always | (isLong ? CharFormat.Back | CharFormat.WeightMask : 0);
        foreach (Look other in all)
        {
            mask &= ~((other.Font != look.Font ? CharFormat.Face : 0) | (other.Script != look.Script ? CharFormat.Above | CharFormat.Below : 0) | (other.Size != look.Size ? CharFormat.SizeMask : 0) | (other.Color != look.Color ? CharFormat.ColorMask : 0) | (other.Back != look.Back ? CharFormat.Back : 0) | (other.IsBold != look.IsBold ? CharFormat.Bold | CharFormat.WeightMask : 0)
                | (other.IsItalic != look.IsItalic ? CharFormat.Italic : 0) | (other.IsUnderlined != look.IsUnderlined ? CharFormat.Underlined : 0) | (other.IsStruck != look.IsStruck ? CharFormat.Struck : 0) | (other.IsProtected != look.IsProtected ? CharFormat.Protected : 0) | (other.Raised != look.Raised ? CharFormat.OffsetMask : 0) | (IsUnseenAlone(other) != IsUnseenAlone(look) ? CharFormat.Hidden : 0));
        }
        (into->Mask, into->Height, into->Offset, into->Color, into->CharSet) = (mask, look.Size, look.Raised, look.Color ?? Contexts.ReferenceOf(SystemColors.Of(SystemColor.WindowText)), 1);
        into->Effects = (look.Script > 0 ? CharFormat.Above : look.Script < 0 ? CharFormat.Below : 0) | (look.IsBold ? CharFormat.Bold : 0) | (look.IsItalic ? CharFormat.Italic : 0) | (look.IsUnderlined ? CharFormat.Underlined : 0) | (look.IsStruck ? CharFormat.Struck : 0) | (look.IsProtected ? CharFormat.Protected : 0) | (look.IsLink || look.Address is not null || links.Any(link => start >= link.From && end <= link.To && start < end) ? CharFormat.Link : 0) | (IsUnseenAlone(look) ? CharFormat.Hidden : 0)
            | (look.Color is null ? CharFormat.ColorMask : 0) | (look.Back is null && (mask & CharFormat.Back) != 0 ? CharFormat.Back : 0);
        Strings.Put(look.Font, into->Name, 32);
        if (isLong)
        {
            (into->Weight, into->BackColor) = ((ushort)(look.IsBold ? BoldWeight : PlainWeight), look.Back ?? Contexts.ReferenceOf(ground ?? SystemColors.Of(SystemColor.Window)));
        }
    }

    /// <summary>Whether it takes what is asked: a place too far out, or a tab before the text's edge, and nothing of it is.</summary>
    private bool Set(ParagraphFormat* asked)
    {
        // The older, shorter shape knows nothing out of the text's edge.
        const int Furthest = (1 << 24) - 1, Shorter = 156;
        ParagraphFormat format = *asked;
        if (format.Size == Shorter)
        {
            (format.Start, format.Offset) = ((format.Mask & ParagraphFormat.MoreMask) != 0 ? format.Start : Math.Max(0, format.Start), Math.Max(0, format.Offset));
        }
        bool Has(uint mask) => (format.Mask & mask) != 0;
        int[] tabs = [.. new ReadOnlySpan<int>(asked->Tab, Has(ParagraphFormat.TabsMask) ? Math.Clamp((int)format.Tabs, 0, ParagraphFormat.MostTabs) : 0)];
        if ((Has(ParagraphFormat.StartMask) && IsOut(format.Start)) || (Has(ParagraphFormat.EndMask) && IsOut(format.End)) || (Has(ParagraphFormat.OffsetMask) && IsOut(format.Offset)) || tabs.Any(tab => tab < 0))
        {
            return false;
        }
        Stand(stance => stance with
        {
            Side = Has(ParagraphFormat.SideMask) ? format.Side : stance.Side, HasBullet = Has(ParagraphFormat.BulletMask) ? format.Numbering != 0 : stance.HasBullet,
            Start = Has(ParagraphFormat.MoreMask) ? Math.Max(0, stance.Start + format.Start) : Has(ParagraphFormat.StartMask) ? format.Start : stance.Start, Hanging = Has(ParagraphFormat.OffsetMask) ? format.Offset : stance.Hanging,
            End = Has(ParagraphFormat.EndMask) ? format.End : stance.End, Tabs = Has(ParagraphFormat.TabsMask) ? tabs : stance.Tabs,
        });
        return true;

        static bool IsOut(int twips) => twips is > Furthest or < -Furthest;
    }

    private const int WithControl = 0x8;

    /// <summary>Shows its text larger or smaller; 0 of 0 as it is.</summary>
    private bool Zoom(int over, int under)
    {
        const int Most = 64;
        bool isGone = (over, under) == (0, 0);
        if (!isGone && (over <= 0 || under <= 0 || (long)over >= (long)under * Most || (long)under >= (long)over * Most))
        {
            return false;
        }
        (zoom, isZoomed) = (isGone ? (1, 1) : (over, under), !isGone);
        Changed(told: false);
        Reveal();
        return true;
    }

    /// <summary>A tenth more or less for each whole turn of the wheel with Control.</summary>
    private void TurnZoom(int turned)
    {
        const int Turn = 120, Step = 10, Least = 10, Most = 500, Whole = 100;
        int wanted = (int)((long)zoom.Over * Whole / zoom.Under) + (turned / Turn * Step);
        if (wanted is >= Least and <= Most)
        {
            Zoom(wanted, Whole);
        }
    }

    /// <summary>How long its text is, counted as asked (GETTEXTLENGTHEX): in letters, or where it is to fill a place in bytes, two a letter but where just those of a page are wanted.</summary>
    private int LengthBy(int how, int page)
    {
        const int WithLineFeeds = 1, Just = 2, Letters = 8, Unicode = 1200;
        string text = (how & WithLineFeeds) != 0 ? Worded : Text;
        return how == 0 || (how & Letters) != 0 ? text.Length : (how & Just) != 0 && page != Unicode ? LetterCalls.PageOf(page).GetByteCount(text) : text.Length * sizeof(char);
    }

    private void Tell(ParagraphFormat* into)
    {
        List<Stance> all = [.. stances.Between(ParagraphOf(start), Math.Max(end, ParagraphOf(start) + 1)).Select(run => run.Has)];
        Stance stance = all[0];
        into->Mask = (all.TrueForAll(other => other.Side == stance.Side) ? ParagraphFormat.SideMask : 0) | (all.TrueForAll(other => other.HasBullet == stance.HasBullet) ? ParagraphFormat.BulletMask : 0) | (all.TrueForAll(other => other.Start == stance.Start) ? ParagraphFormat.StartMask : 0)
            | (all.TrueForAll(other => other.End == stance.End) ? ParagraphFormat.EndMask : 0) | (all.TrueForAll(other => other.Hanging == stance.Hanging) ? ParagraphFormat.OffsetMask : 0) | (all.TrueForAll(other => other.Tabs.SequenceEqual(stance.Tabs)) ? ParagraphFormat.TabsMask : 0);
        (into->Numbering, into->Side, into->Start, into->End, into->Offset, into->Tabs) = (stance.HasBullet ? (ushort)1 : (ushort)0, (ushort)stance.Side, stance.Start, stance.End, stance.Hanging, (short)stance.Tabs.Count);
        for (int i = 0; i < Math.Min(stance.Tabs.Count, ParagraphFormat.MostTabs); i++)
        {
            into->Tab[i] = stance.Tabs[i];
        }
    }
}
