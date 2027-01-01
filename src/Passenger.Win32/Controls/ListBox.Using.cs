using System.Globalization;

namespace Passenger.Win32;

/// <summary>What a person does in a list box: the keys, the letters, the mouse and the wheel, each as Windows told tests/Win32Asks' lists.</summary>
internal sealed unsafe partial class ListBox
{
    private const char ToLetter = '@';

    /// <summary>The columns or rows a notch of the wheel goes by.</summary>
    private const int EachNotch = 3;

    /// <summary>Whether the mouse is held on it, and whether its going up tells nothing, as after a second press soon behind the first.</summary>
    private bool isHeld;
    private bool isTold;

    /// <summary>The rows chosen as the button went down, which those dragged over are added to; none where they take their place.</summary>
    private bool[]? kept;

    private int turned;

    /// <summary>What a combo box does with a row a person lets go of the mouse over in the list it opened: there the row under the mouse is the one lit, with no button
    /// held. None in a list that always shows.</summary>
    public Action<int>? Picked { get; set; }

    /// <summary>Whether the row the keys are at is marked in the list a combo box opened.</summary>
    public bool IsMarked { get; set; }

    /// <summary>Whether it is a combo box's, which has the keys itself.</summary>
    private bool IsOfCombo => Window.Class.Name == OfCombo;

    /// <summary>The class of a combo box's list, whose line is of the color of what is chosen.</summary>
    public const string OfCombo = "ComboLBox";

    protected override bool TakesKeys => !IsOfCombo;

    /// <summary>Whether several are chosen in one go, by Shift and by dragging, and not each by itself.</summary>
    private bool ChoosesRanges => Window.Has(ListStyle.ExtendedSelection);

    /// <summary>How many rows show whole from the first on.</summary>
    private int Showing
    {
        get
        {
            if (IsMultiColumn)
            {
                return PerColumn * Math.Max(1, Client.Width / ColumnWidth);
            }
            (int count, int room) = (0, Client.Height);
            while (first + count < rows.Count && room >= rows[first + count].Height)
            {
                room -= rows[first + count++].Height;
            }
            return Math.Max(1, count);
        }
    }

    private bool ScrollsAcross => !IsMultiColumn && Window.Has(Style.HorizontalScroll);

    private static bool IsHeldDown(int key) => InputCalls.GetKeyState(key) < 0;

    private nint? Used(uint message, nint w, nint l)
    {
        const int LeftHeld = 1;
        switch (message)
        {
            case Wm.MouseMove when Picked is not null && !isHeld:
                if ((w & LeftHeld) == 0 && Under(new Point((short)l, (short)(l >> 16))) is { } over && over != current)
                {
                    ChooseAlone(over);
                }
                return 0;
            case Wm.LeftButtonDoubleClick when Picked is not null:
                Press(new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.LeftButtonUp when Picked is not null:
                bool pressed = isHeld;
                Desk.CaptureBy(0);
                if (pressed && Under(new Point((short)l, (short)(l >> 16))) is { } row)
                {
                    Picked(row);
                }
                return 0;
            case Wm.SetFocus or Wm.KillFocus:
                Repaint();
                Tell(message == Wm.SetFocus ? ListStyle.GotKeys : ListStyle.LostKeys);
                return 0;
            case Wm.GetDialogCode:
                const int WantsArrows = 0x1, WantsCharacters = 0x80;
                return WantsArrows | WantsCharacters;
            case Wm.KeyDown when !IsTakenByHolder((int)w):
                Key((int)w);
                return 0;
            case Wm.KeyDown:
                return 0;
            case Wm.Char:
                Type((char)w);
                return 0;
            case Wm.LeftButtonDown:
                if (IsOfCombo && Builtin.Of<ComboBox>(Window.Parent) is { } combo)
                {
                    // That of one whose list always shows: another's is in a window of its own.
                    InputCalls.SetFocus(combo.Window.Handle);
                }
                Press(new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.LeftButtonDoubleClick:
                Hold();
                isTold = true;
                TellChoice(ListStyle.PressedTwice);
                return 0;
            case Wm.MouseMove when isHeld:
                Drag(new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.Timer when w == AgainTimer:
                Desk.Mine.Stop(Window.Handle, AgainTimer);
                if (isHeld)
                {
                    Drag(last, again: true);
                }
                return 0;
            case Wm.LeftButtonUp when isHeld:
                Desk.CaptureBy(0);
                if (rows.Count > 0 && !isTold)
                {
                    TellChoice(ListStyle.SelectionChanged);
                }
                return 0;
            case Wm.CaptureChanged:
                (isHeld, kept) = (false, null);
                return 0;
            case Wm.MouseWheel when !IsHeldDown(VirtualKey.Control) && !IsHeldDown(VirtualKey.Shift):
                Turn((short)(w >> 16));
                return 0;
            case Wm.VerticalScroll:
                ScrollBy((int)w & 0xFFFF, (int)(w >> 16) & 0xFFFF);
                return 0;
            case Wm.HorizontalScroll:
                ScrollAcrossBy((int)w & 0xFFFF, (int)(w >> 16) & 0xFFFF);
                return 0;
            default:
                return null;
        }
    }

    /// <summary>Its holder may take a key itself (WM_VKEYTOITEM), or name the row to go to.</summary>
    private bool IsTakenByHolder(int key)
    {
        const int Ordinary = -1;
        if (!Window.Has(ListStyle.AsksForKeys))
        {
            return false;
        }
        int does = (int)Desk.Tell(Window, Wm.KeyToItem, WindowKeeper.Pair(key, caret), Window.Handle);
        if (does >= 0 && Holds(does))
        {
            Go(does, ranges: false);
        }
        return does != Ordinary;
    }

    /// <summary>What was done to its rows, of which its holder hears only where it asked to, or where it is a combo box's.</summary>
    private void TellChoice(int what)
    {
        if (IsOfCombo || Window.Has(ListStyle.Notifies))
        {
            Tell(what);
        }
    }

    private void Key(int key)
    {
        int page = Math.Max(1, Showing - 1), beside = IsMultiColumn ? PerColumn : 1;
        if (key == VirtualKey.Space)
        {
            if (ChoosesMany && rows.Count > 0)
            {
                Toggle(caret, adds: false);
                TellChoice(ListStyle.SelectionChanged);
            }
            return;
        }
        if (key is VirtualKey.Left or VirtualKey.Right && ScrollsAcross)
        {
            ScrollAcrossBy(key == VirtualKey.Left ? 0 : 1, 0);
            return;
        }
        int? asked = key switch
        {
            VirtualKey.Up => caret - 1, VirtualKey.Down => caret + 1, VirtualKey.Left => caret - beside, VirtualKey.Right => caret + beside, VirtualKey.PageUp => caret - page, VirtualKey.PageDown => caret + page,
            VirtualKey.Home => 0, VirtualKey.End => rows.Count - 1, _ => null,
        };
        if (asked is not { } to || rows.Count == 0)
        {
            return;
        }
        to = Math.Clamp(to, 0, rows.Count - 1);
        // Where the row it is at isn't the one chosen, as with none, or once rows were put in above, the first key chooses that row, unless it would go to the chosen one.
        bool stays = !ChoosesMany && current != caret && to != current && key is VirtualKey.Up or VirtualKey.Down or VirtualKey.Left or VirtualKey.Right;
        Go(stays ? caret : to, ranges: IsHeldDown(VirtualKey.Shift));
    }

    /// <summary>The keys go to a row, which is chosen in the way its style has it; its holder hears of it where that changes anything, or may.</summary>
    private void Go(int to, bool ranges)
    {
        if (!ChoosesMany && !ChoosesNone && to == current)
        {
            return;
        }
        if (ChoosesRanges)
        {
            if (ranges)
            {
                (caret, kept) = (to, null);
                ChooseRange();
                Reveal(to);
            }
            else
            {
                ChooseAlone(to);
            }
        }
        else if (ChoosesMany || ChoosesNone)
        {
            (caret, current) = (to, ChoosesNone ? to : current);
            Reveal(to);
            Repaint();
        }
        else
        {
            ChooseAlone(to);
        }
        TellChoice(ListStyle.SelectionChanged);
    }

    /// <summary>The rows from where choosing began to where the keys are: that one itself stays as it was.</summary>
    private void ChooseRange()
    {
        for (int i = 0; i < rows.Count; i++)
        {
            bool isWithin = (i > anchor && i <= caret) || (i < anchor && i >= caret);
            rows[i].Chosen = isWithin || (i == anchor ? rows[i].Chosen : kept is not null && i < kept.Length && kept[i]);
        }
        Repaint();
    }

    /// <summary>One row more chosen, or let go of; where several are chosen in one go it is alone unless it is added.</summary>
    private void Toggle(int row, bool adds)
    {
        if (ChoosesRanges && !adds)
        {
            ChooseAlone(row);
            return;
        }
        rows[row].Chosen = !rows[row].Chosen;
        (caret, anchor) = (row, row);
        Reveal(row);
        Repaint();
    }

    /// <summary>The next row that begins with a letter, round again from the top; what Control makes of one is still that letter.</summary>
    private void Type(char typed)
    {
        typed = typed < ' ' && IsHeldDown(VirtualKey.Control) ? (char)(typed + ToLetter) : typed;
        if (typed <= ' ' || !HasStrings || rows.Count == 0)
        {
            return;
        }
        string begins = typed.ToString();
        int found = Enumerable.Range(1, rows.Count).Select(by => (caret + by) % rows.Count).FirstOrDefault(row => rows[row].Text.StartsWith(begins, true, CultureInfo.CurrentCulture), -1);
        if (found >= 0)
        {
            Go(found, ranges: false);
        }
    }

    /// <summary>The row under a point of it; none beside it or below the last.</summary>
    private int? Under(Point at)
    {
        if (!Client.Holds(at))
        {
            return null;
        }
        if (IsMultiColumn)
        {
            int row = first + (at.X / ColumnWidth * PerColumn) + (at.Y / height);
            return at.Y / height < PerColumn && row < rows.Count ? row : null;
        }
        int under = first;
        for (int foot = 0; under < rows.Count; under++)
        {
            foot += rows[under].Height;
            if (at.Y < foot)
            {
                return under;
            }
        }
        return null;
    }

    /// <summary>The row nearest to a point: beside the box the one at its height, below the last that one.</summary>
    private int Nearest(Point at)
    {
        Point within = new(Math.Clamp(at.X, 0, Math.Max(0, Client.Width - 1)), Math.Clamp(at.Y, 0, Math.Max(0, Client.Height - 1)));
        return Under(within) ?? Math.Max(0, Math.Min(rows.Count, first + Showing) - 1);
    }

    private void Hold()
    {
        Desk.CaptureBy(Window.Handle);
        isHeld = true;
    }

    private void Press(Point at)
    {
        Hold();
        isTold = false;
        if (Under(at) is not { } pressed || ChoosesNone)
        {
            caret = Nearest(at);
            current = ChoosesNone ? caret : current;
            Repaint();
            return;
        }
        bool adds = IsHeldDown(VirtualKey.Control);
        if (ChoosesRanges && IsHeldDown(VirtualKey.Shift))
        {
            kept = adds ? Chosen() : null;
            caret = pressed;
            ChooseRange();
        }
        else if (ChoosesMany)
        {
            Toggle(pressed, adds);
            kept = adds ? Chosen() : null;
        }
        else
        {
            ChooseAlone(pressed);
        }

        bool[] Chosen() => [.. rows.Select(row => row.Chosen)];
    }

    /// <summary>How long after a move past its head or foot it scrolls by one row more, in milliseconds, and that timer's number.</summary>
    private const int Again = 100, AgainTimer = 0x7FF4;

    private Point last;

    /// <summary>Beside the box only the row the keys are at goes with the mouse, and past its head or foot each move scrolls it by a row, and a moment later by
    /// one more.</summary>
    private void Drag(Point at, bool again = false)
    {
        if (rows.Count == 0)
        {
            return;
        }
        if (!IsMultiColumn && (at.Y < 0 || at.Y >= Client.Height))
        {
            ScrollTo(first + (at.Y < 0 ? -1 : 1));
            last = at;
            if (!again)
            {
                Desk.Mine.Start(Window.Handle, AgainTimer, Again, 0);
            }
        }
        caret = Nearest(at);
        if (ChoosesRanges)
        {
            ChooseRange();
        }
        else if (!ChoosesMany && !ChoosesNone && Under(at) is { } over)
        {
            ChooseAlone(over);
        }
        Repaint();
    }

    /// <summary>The wheel by its notches, which is the box's own also where there is nothing to scroll.</summary>
    private void Turn(int by)
    {
        const int Notch = 120;
        turned += by;
        int rowsBy = turned * EachNotch / Notch;
        turned -= rowsBy * Notch / EachNotch;
        if (IsMultiColumn ? PerColumn * Math.Max(1, Client.Width / ColumnWidth) < rows.Count : Fitting < rows.Count)
        {
            ScrollTo(first - (rowsBy * (IsMultiColumn ? PerColumn : 1)));
        }
    }

    private void ScrollBy(int what, int where)
    {
        int page = Math.Max(1, Showing - 1);
        ScrollTo(what switch { 0 => first - 1, 1 => first + 1, 2 => first - page, 3 => first + page, 4 or 5 => Window.Bars[1].Dragged ?? where, 6 => 0, 7 => rows.Count, _ => first });
    }

    /// <summary>To the side by columns where it stands in several, else by a letter's width or two thirds of what shows.</summary>
    private void ScrollAcrossBy(int what, int where)
    {
        if (IsMultiColumn)
        {
            int column = first / PerColumn, page = Math.Max(1, Client.Width / ColumnWidth);
            ScrollTo(PerColumn * what switch { 0 => Math.Max(0, column - 1), 1 => column + 1, 2 => Math.Max(0, column - page), 3 => column + page, 4 or 5 => Window.Bars[0].Dragged ?? where, 6 => 0, 7 => rows.Count, _ => column });
            return;
        }
        int step = Face.MiddleWidth, most = Client.Width * 2 / 3;
        across = what switch { 0 => across - step, 1 => across + step, 2 => across - most, 3 => across + most, 4 or 5 => Window.Bars[0].Dragged ?? where, 6 => 0, 7 => extent, _ => across };
        Changed();
    }
}
