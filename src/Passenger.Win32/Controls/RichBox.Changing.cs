namespace Passenger.Win32;

/// <summary>What changes a rich text and how it is taken back: each change with the looks it took away and brought, one after another and by a name, back and
/// forth. A word that is protected its program is asked about.</summary>
internal sealed unsafe partial class RichBox
{
    /// <summary>What a change is called (UNDONAMEID).</summary>
    private const int Unknown = 0, Typing = 1, Deleting = 2, Cutting = 4, Pasting = 5;

    /// <summary>Part of a text as it was or is: its words, and what each of them has.</summary>
    private sealed record Piece(string Text, IReadOnlyList<(int Length, Look Has)> Looks, IReadOnlyList<(int Length, Stance Has)> Stances);

    /// <summary>A piece put in place of another, and what was chosen before and after.</summary>
    private sealed record Step(int At, Piece Gone, Piece Come, int Name, (int Anchor, int Caret) Before, (int Anchor, int Caret) After);

    private readonly Stack<Step> done = new();
    private readonly Stack<Step> undone = new();

    /// <summary>What each character has, and each paragraph by its characters, the end of the text among them.</summary>
    private readonly Runs<Look> looks = new(new Look("Segoe UI", 180));
    private readonly Runs<Stance> stances = new(new Stance { Side = window.HasExtended(ExtendedStyle.RightToLeft) ? Stance.Right : Stance.Left });

    /// <summary>The look the box gives what has none of its own, and one asked for where nothing is chosen, for what is typed there next.</summary>
    private Look own = new("Segoe UI", 180);
    private Look? next;

    /// <summary>What the next change is called, and the looks what it brings has; none for as it is where it goes.</summary>
    private int name = Unknown;
    private (IReadOnlyList<(int Length, Look Has)> Looks, IReadOnlyList<(int Length, Stance Has)> Stances)? brought;

    /// <summary>Whether a change is one being taken back, or one of no one's, which can't be.</summary>
    private bool isSilent;

    private Piece PieceOf(int from, int to) => new(Text[from..to], [.. looks.Between(from, to).Select(run => (run.To - run.From, run.Has))], [.. stances.Between(from, to).Select(run => (run.To - run.From, run.Has))]);

    /// <summary>The look of what is typed now: as the letter before in the paragraph has it, else as the next.</summary>
    private Look TypingLook => next ?? Shown(caret > ParagraphOf(caret) ? looks.At(caret - 1) : looks.At(caret), caret);

    /// <summary>A look for what comes at a place: none is hidden, and behind a link's last word it is that of what follows, as only what comes between its words is the link's.</summary>
    private Look Shown(Look look, int at)
    {
        if (!holdsUnseen)
        {
            return look;
        }
        Look follows = looks.At(at);
        look = look.Address is not null && (follows.IsHidden || follows.Address != look.Address) ? follows : look;
        return look with { IsHidden = false, Address = follows.IsHidden ? null : look.Address };
    }

    protected override void Edited(int at, int removed, int added)
    {
        Shift(at, removed, added);
        // The words are changed already: what was there is what the looks still tell.
        (IReadOnlyList<(int, Look)> come, IReadOnlyList<(int, Stance)> stand) = brought ?? ([(added, pending ?? own)], [(added, stances.At(at))]);
        looks.Put(at, removed, come);
        holdsUnseen |= come.Any(run => run.Item2.IsHidden);
        stances.Put(at, removed, stand);
        (brought, pending) = (null, null);
        links = detectsLinks ? Apart(Linked(at, removed, added)) : [];
    }

    /// <summary>The addresses but those a link says apart from its words, which is one already.</summary>
    private IReadOnlyList<(int From, int To)> Apart(List<(int From, int To)> found) =>
        !holdsUnseen ? found : [.. found.Where(link => !looks.Between(link.From, link.To).Any(run => run.Has.Address is not null))];

    /// <summary>The addresses there are after a change: those of the paragraphs it touched are looked for again.</summary>
    private List<(int From, int To)> Linked(int at, int removed, int added)
    {
        (int from, int more) = (ParagraphOf(at), added - removed);
        int to = Text.IndexOf('\n', at + added) is >= 0 and int ends ? ends : Text.Length;
        return [.. links.TakeWhile(link => link.To <= from), .. RichLinks.In(Text.AsSpan(from, to - from)).Select(link => (link.From + from, link.To + from)), .. links.SkipWhile(link => link.From < at + removed || link.From + more < to).Select(link => (link.From + more, link.To + more))];
    }

    /// <summary>The look of what is about to come.</summary>
    private Look? pending;

    /// <summary>Puts words in place of what is chosen, and keeps how to take that back.</summary>
    /// <param name="chosen">What is chosen as it is taken back and done again, where that is another than what is changed.</param>
    private void Put(string words, int called, bool typesOn = false, ((int, int) Before, (int, int) After)? chosen = null)
    {
        words = words.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (start == end && start > 0 && IsUnseen(start) && IsUnseen(start - 1))
        {
            // In the middle of what isn't seen is behind it.
            int behind = start;
            while (behind < Text.Length && IsUnseen(behind))
            {
                behind++;
            }
            (anchor, caret) = (behind, behind);
        }
        (int from, int to) = (start, end);
        Piece gone = PieceOf(from, to);
        (int, int) before = (anchor, caret);
        pending = brought is null ? from < to ? Shown(looks.At(from), to) : TypingLook : null;
        Replace(words, () =>
        {
            next = null;
            Keep(new Step(from, gone, PieceOf(from, from + words.Length), called, chosen?.Before ?? before, chosen?.After ?? (anchor, caret)));
            (goesOn, name, isSilent) = (typesOn, Unknown, false);
        });
    }

    /// <summary>What is chosen goes with its looks as rich text, and as text for programs that take that alone.</summary>
    protected override void Copy()
    {
        if (start < end)
        {
            Clip.Put(Chosen);
        }
    }

    /// <summary>What is chosen, as another program may take it.</summary>
    private Clipped Chosen
    {
        get
        {
            byte[] rich = System.Text.Encoding.ASCII.GetBytes(RichText.Write(Text[start..end], [.. looks.Between(start, end)], [.. stances.Between(start, end + 1)], start, isWhole: false) + '\0');
            return new Clipped(Text[start..end].Replace("\n", "\r\n", StringComparison.Ordinal), Formats: [new ClippedFormat(ClippedFormat.Rich, rich)]);
        }
    }

    /// <summary>Whether what is there is pasted as text alone, as an app asked.</summary>
    private bool pastesPlain;

    /// <summary>Whether there is something to paste of a format, 0 for any.</summary>
    private static bool CanPaste(uint format)
    {
        bool isRich = format >= ClippedFormat.FirstNamed && ClippedFormat.NameOf((ushort)format) == ClippedFormat.Rich;
        return (format is 0 or ClipFormat.Text or ClipFormat.UnicodeText && Clip.Text is { Length: > 0 }) || ((format == 0 || isRich) && Clip.Rich is not null);
    }

    /// <summary>Rich text comes with its looks where all of it has room, any other as text.</summary>
    protected override void Paste()
    {
        if (ReadOnly || pastesPlain || Clip.Rich is not { } rich || OfRich(RichText.Read(rich, own, Unsaid)) is not { Text.Length: > 0 } read || read.Text.Length > Room)
        {
            base.Paste();
            return;
        }
        brought = (read.Looks, Standing(read));
        Change(read.Text);
        brought = null;
    }

    /// <summary>One typed right behind the last is one with it.</summary>
    private void Keep(Step made)
    {
        undone.Clear();
        if (isSilent)
        {
            // What was done before stood by places that are others now, and Windows lets go of it too.
            done.Clear();
            return;
        }
        if (made.Name == Typing && goesOn && made.Gone.Text.Length == 0 && done.TryPeek(out Step? last) && last.Name == Typing && last.At + last.Come.Text.Length == made.At)
        {
            done.Pop();
            made = last with { Come = PieceOf(last.At, made.At + made.Come.Text.Length), After = made.After };
        }
        done.Push(made);
        modified = true;
    }

    protected override void Change(string text, bool typesOn = false) => Change(text, typesOn, null);

    private void Change(string text, bool typesOn, ((int, int), (int, int))? chosen)
    {
        if (ReadOnly || (text.Length == 0 && start == end) || IsRefused())
        {
            return;
        }
        Put(text, name != Unknown ? name : text.Length > 0 ? Typing : Deleting, typesOn, chosen);
    }

    protected override bool Undo() => Goes(done, undone, back: true);

    private bool Redo() => Goes(undone, done, back: false);

    private bool Goes(Stack<Step> from, Stack<Step> to, bool back)
    {
        if (ReadOnly || !from.TryPop(out Step? step))
        {
            return false;
        }
        (Piece gone, Piece come) = back ? (step.Come, step.Gone) : (step.Gone, step.Come);
        Step[] kept = [.. undone];
        (anchor, caret, brought, isSilent) = (step.At, step.At + gone.Text.Length, (come.Looks, come.Stances), true);
        (int, int) stands = back ? step.Before : step.After;
        settles = stands;
        Replace(come.Text, () =>
        {
            (isSilent, goesOn, next) = (false, false, null);
            undone.Clear();
            Array.ForEach([.. kept.Reverse()], undone.Push);
            to.Push(step);
            modified = true;
        });
        return true;
    }

    /// <summary>Where the choice goes as the change being made is done.</summary>
    private (int Anchor, int Caret)? settles;

    /// <summary>Changes the looks of what is chosen, or of what is typed there next.</summary>
    private void Dress(Func<Look, Look> into)
    {
        if (start == end)
        {
            next = into(TypingLook);
            return;
        }
        Dressed(start, end, () => looks.Change(start, end, into));
    }

    /// <summary>Changes how the paragraphs chosen stand.</summary>
    private void Stand(Func<Stance, Stance> into)
    {
        int from = ParagraphOf(start), ends = Text.IndexOf('\n', Math.Max(start, end > start ? end - 1 : end)), to = ends < 0 ? Text.Length + 1 : ends + 1;
        Dressed(from, Math.Min(to, Text.Length), () => stances.Change(from, to, into));
    }

    private void Dressed(int from, int to, Action change)
    {
        Piece before = PieceOf(from, to);
        change();
        Lay(from, to - from, to - from);
        Keep(new Step(from, before, PieceOf(from, to), Unknown, (anchor, caret), (anchor, caret)));
        (goesOn, modified) = (false, true);
        Changed(told: true, isLaid: true);
    }

    /// <summary>Whether something of what is about to change is protected and the program says no to it (EN_PROTECTED).</summary>
    private bool IsRefused()
    {
        const uint Hears = 0x200000;
        (int from, int to) = start < end ? (start, end) : (Math.Max(0, caret - 1), caret);
        if ((events & Hears) == 0 || !looks.Between(from, Math.Max(to, from + 1)).Any(run => run.Has.IsProtected))
        {
            return false;
        }
        Asking told = new() { Told = new Notice { From = Window.Handle, Id = Window.Id, What = Protects }, First = start, Last = end };
        return Desk.Tell(Window, Wm.Notify, Window.Id, (nint)(&told)) != 0;
    }
}
