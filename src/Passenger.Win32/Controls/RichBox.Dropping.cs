using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>What is dragged out of a rich edit box and dropped into one: a press on what is chosen drags it, moved or, with Control, copied, by one change that Undo takes back. The
/// program is asked by its IRichEditOleCallback what may be dropped and what is to become of it; with none, text is taken as it comes.</summary>
internal sealed unsafe partial class RichBox
{
    private const uint Copied = 1, MovedOn = 2, MayScroll = 0x80000000, HeldControl = 0x8, HeldShift = 0x4;

    /// <summary>Where in the program's table its calls are, and what it is asked of (RECO_DROP).</summary>
    private const int AsksIfTaken = 8, AsksWhat = 11, OfDrop = 1;

    private nint asked;

    /// <summary>Where a person pressed on what is chosen, which drags it once the mouse goes some way, and else brings the caret there.</summary>
    private Point? held;

    /// <summary>The choice as it was before something came over the box.</summary>
    private (int Anchor, int Caret)? stood;

    /// <summary>What is dragged out of this box: its part of the text, and whether it came back into the box itself.</summary>
    private (int From, int To, bool CameBack)? drags;

    /// <summary>What the program did to the text meanwhile: nothing, a change, or all of it set anew.</summary>
    private Meanwhile meanwhile;

    /// <summary>A change as something is dragged out is told once that is done.</summary>
    private bool owesChange;

    private enum Meanwhile
    {
        None,
        Changed,
        SetAnew,
    }

    /// <summary>What is dragged out goes with the text about it; what comes right before or behind it is none of it.</summary>
    private void Shift(int at, int removed, int added)
    {
        if (drags is not var (from, to, cameBack))
        {
            return;
        }
        meanwhile = at == 0 && removed > 0 && Text.Length == added ? Meanwhile.SetAnew : meanwhile == Meanwhile.None ? Meanwhile.Changed : meanwhile;
        int first = from < at ? from : from >= at + removed ? from + added - removed : at + added;
        int last = to <= at ? to : to >= at + removed ? to + added - removed : at;
        drags = (first, Math.Max(first, last), cameBack);
    }

    /// <summary>Takes drops from its first moment on, before the program could take them in its place.</summary>
    private void TakeDrops()
    {
        nint target;
        if (ComCalls.Made(new Drops(this), typeof(IDropsTaken).GUID, &target) == Results.Ok)
        {
            Dragging.Register(Window.Handle, target);
            Marshal.Release(target);
        }
    }

    private void LeaveDrops()
    {
        Dragging.Revoke(Window.Handle);
        AskOf(0);
    }

    /// <summary>EM_SETOLECALLBACK: whom it asks from now on.</summary>
    private void AskOf(nint program)
    {
        if (program != 0)
        {
            Marshal.AddRef(program);
        }
        if (asked != 0)
        {
            Marshal.Release(asked);
        }
        asked = program;
    }

    /// <summary>Whether a place is on something chosen.</summary>
    private bool IsOnChosen(Point at)
    {
        (int near, int line) = CharacterAt(at);
        int top = TopOf(line);
        if (start == end || at.Y < top || at.Y >= top + SizeOf(line).High)
        {
            return false;
        }
        // The nearest place is between two letters: the one under the mouse is before it or behind it.
        int under = near > Lines[line].Start && (PlaceOf(near) is not { } place || at.X < place.X || LineOf(near) != line) ? near - 1 : near;
        return under >= start && under < end;
    }

    private void Hold(Point at)
    {
        InputCalls.SetFocus(Window.Handle);
        Desk.CaptureBy(Window.Handle);
        held = at;
    }

    /// <summary>The mouse with something held: far enough from where it was pressed, it is dragged.</summary>
    private void Pull(Point to)
    {
        const int Far = 4;
        if (held is { } from && (Math.Abs(to.X - from.X) > Far || Math.Abs(to.Y - from.Y) > Far))
        {
            held = null;
            DragOut();
        }
    }

    /// <summary>Let go without having been dragged: the caret comes where it was pressed.</summary>
    private void Release(Point at)
    {
        held = null;
        Desk.CaptureBy(0);
        base.Press(at, twice: false);
        Desk.CaptureBy(0);
    }

    private void DragOut()
    {
        (int from, int to) = (start, end);
        uint may = Copied | MovedOn | MayScroll, did = 0, first = may;
        if (asked != 0)
        {
            AskEffect(true, 0, &first);
        }
        (drags, meanwhile) = ((from, to, false), Meanwhile.None);
        (Piece before, int steps) = (PieceOf(0, Text.Length), done.Count);
        nint data, source;
        if (ComCalls.Made(new ClippedData(Chosen), typeof(IDataHeld).GUID, &data) == Results.Ok && ComCalls.Made(new DraggedBySystem(mayDrop: first != 0), typeof(IDragged).GUID, &source) == Results.Ok)
        {
            Dragging.Do(data, source, may, &did);
            Marshal.Release(data);
            Marshal.Release(source);
        }
        if ((did & MovedOn) != 0 && drags is (var low, var high, false) && !ReadOnly && !Window.Destroyed)
        {
            TakeOut(low, high, (from, to), before, steps);
        }
        drags = null;
        if (owesChange && !Window.Destroyed)
        {
            owesChange = false;
            TellChange();
        }
    }

    /// <summary>What was moved elsewhere goes, where it stands by now. What the program chose meanwhile stays so, and what it did to the text is taken back with it, as one.</summary>
    private void TakeOut(int from, int to, (int Anchor, int Caret) chosen, Piece before, int steps)
    {
        Meanwhile did = meanwhile;
        (int Anchor, int Caret) stands = (Past(anchor), Past(caret));
        if (from < to)
        {
            (anchor, caret, name) = (from, to, Cutting);
            Change(string.Empty, typesOn: false, (chosen, stands));
            Choose(stands.Anchor, stands.Caret);
        }
        if (did == Meanwhile.None)
        {
            return;
        }
        while (done.Count > (did == Meanwhile.SetAnew ? 0 : steps))
        {
            done.Pop();
        }
        Piece now = PieceOf(0, Text.Length);
        done.Push(new Step(0, did == Meanwhile.SetAnew ? now : before, now, Cutting, chosen, stands));

        int Past(int at) => at <= from ? at : at >= to ? at - (to - from) : from;
    }

    private void AskEffect(bool isAtStart, uint keys, uint* effect) => ((delegate* unmanaged<nint, int, uint, uint*, int>)(*(nint**)asked)[AsksWhat])(asked, isAtStart ? 1 : 0, keys, effect);

    private bool AskIfTaken(nint data, bool isDropped)
    {
        ushort format = 0;
        return asked == 0 || ((delegate* unmanaged<nint, nint, ushort*, uint, int, nint, int>)(*(nint**)asked)[AsksIfTaken])(asked, data, &format, OfDrop, isDropped ? 1 : 0, 0) == Results.Ok;
    }

    /// <summary>Something came over the box: whether it may be dropped; one that says no is asked again as it goes on.</summary>
    private bool Comes(nint data)
    {
        if (ReadOnly)
        {
            return false;
        }
        stood = (anchor, caret);
        return AskIfTaken(data, isDropped: false);
    }

    /// <summary>The caret shows where it would be dropped; what would be done with it then.</summary>
    private uint Over(uint keys, Point at, uint allowed)
    {
        if (stood is null)
        {
            return 0;
        }
        uint would = (keys & HeldControl) != 0 ? Copied : MovedOn;
        would = (would & allowed) != 0 ? would : allowed & (Copied | MovedOn);
        if (asked != 0)
        {
            AskEffect(false, keys, &would);
        }
        Point within = new(at.X - Window.ClientCorner.X, at.Y - Window.ClientCorner.Y);
        if (would != 0)
        {
            ScrollNear(within);
            anchor = caret = CharacterAt(within).Character;
            atEnd = false;
            Repaint();
        }
        return would & allowed;
    }

    /// <summary>Goes on by a line where something is held at its upper or lower edge.</summary>
    private void ScrollNear(Point within)
    {
        const int Edge = 8, Up = 0, Down = 1;
        if (within.Y < Edge || within.Y >= Client.Height - Edge)
        {
            Desk.Send(Window, Em.Scroll, within.Y < Edge ? Up : Down);
        }
    }

    private void Leaves()
    {
        if (stood is { } before)
        {
            (anchor, caret, stood) = (before.Anchor, before.Caret, null);
            Repaint();
        }
    }

    /// <summary>Something is dropped: what was done with it.</summary>
    private uint Dropped(nint data, uint keys, Point at, uint allowed)
    {
        uint does = Over(keys, at, allowed);
        int place = caret;
        (int From, int To, bool CameBack)? own = drags;
        if (does == 0 || (own is { } mine && place >= mine.From && place < mine.To))
        {
            Leaves();
            return 0;
        }
        (int Anchor, int Caret) before = stood ?? (place, place);
        stood = null;
        if (!AskIfTaken(data, isDropped: true))
        {
            return 0;
        }
        if (own is { } moved)
        {
            drags = moved with { CameBack = true };
            Move(moved.From, moved.To, place, before, isCopied: (does & MovedOn) == 0);
            return does;
        }
        InputCalls.SetFocus(Window.Handle);
        Clipped given = Clip.Read(data, own: false);
        string? text = given.Text, rich = given.Formats?.FirstOrDefault(each => each.Name == ClippedFormat.Rich) is { } written ? System.Text.Encoding.Latin1.GetString(written.Bytes).TrimEnd('\0') : null;
        Piece? piece = rich is not null && OfRich(RichText.Read(rich, this.own, Unsaid)) is { Text.Length: > 0 } read ? read : null;
        string words = piece?.Text ?? text?.ReplaceLineEndings("\n") ?? string.Empty;
        if (words.Length == 0 || words.Length > Room)
        {
            return 0;
        }
        (anchor, caret, name) = (place, place, Pasting);
        brought = piece is not null ? (piece.Looks, Standing(piece)) : null;
        Change(words);
        brought = null;
        return does;
    }

    /// <summary>A part of the text put elsewhere in it, or once more, as one change; it is what is chosen then.</summary>
    private void Move(int from, int to, int place, (int Anchor, int Caret) before, bool isCopied)
    {
        InputCalls.SetFocus(Window.Handle);
        (int low, int high) = isCopied ? (place, place) : (Math.Min(from, place), Math.Max(to, place));
        Piece moved = PieceOf(from, to);
        Piece[] parts = isCopied ? [moved] : place <= from ? [moved, PieceOf(place, from)] : [PieceOf(to, place), moved];
        int at = isCopied || place <= from ? place : place - (to - from);
        (anchor, caret, name) = (low, high, Pasting);
        brought = ([.. parts.SelectMany(part => part.Looks)], [.. parts.SelectMany(part => part.Stances)]);
        Change(string.Concat(parts.Select(part => part.Text)), typesOn: false, (before, (at, at + moved.Text.Length)));
        brought = null;
        Choose(at, at + moved.Text.Length);
    }

    private void Choose(int from, int to)
    {
        (anchor, caret, atEnd) = (from, to, false);
        Moved();
    }

    /// <summary>IDropTarget, as the system drags over the box.</summary>
    [GeneratedComClass]
    private sealed partial class Drops(RichBox box) : IDropsTaken
    {
        private uint may;

        public int DragEnter(nint data, uint keys, Point at, uint* effect)
        {
            may = *effect;
            *effect = box.Comes(data) ? box.Over(keys, at, may) : 0;
            return Results.Ok;
        }

        public int DragOver(uint keys, Point at, uint* effect)
        {
            *effect = box.Over(keys, at, may);
            return Results.Ok;
        }

        public int DragLeave()
        {
            box.Leaves();
            return Results.Ok;
        }

        public int Drop(nint data, uint keys, Point at, uint* effect)
        {
            *effect = box.Dropped(data, keys, at, may);
            return Results.Ok;
        }
    }
}
