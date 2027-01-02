namespace Passenger.Win32;

/// <summary>What a person does with a combo box, as Windows told tests/Win32Asks' combos: its list opened under it by F4, Alt with an arrow or a press, a row
/// chosen in it by the keys or the mouse, and the row changed by the keys and the wheel while it is closed.</summary>
internal sealed unsafe partial class ComboBox
{
    /// <summary>How many rows its list shows at most where its holder says nothing of that (CB_SETMINVISIBLE).</summary>
    private int mostShown = 30;

    private DropWindow? drop;

    /// <summary>The words in its field that its holder has heard of, or that came there without being typed: of those it hears nothing.</summary>
    private string said = string.Empty;

    /// <summary>Whether its list closes with the row lit in it taken; else the row stays that it told of last.</summary>
    private bool agrees;

    /// <summary>The row that was chosen before one typed on in its open list.</summary>
    private int kept = -1;

    private int turned;

    private bool IsSimple => Kind == ComboStyle.Simple;

    private bool IsOpen => drop is not null && Desk.Mine.Input.Dropped == drop;

    /// <summary>The row lit in its open list, which is the one chosen as long as that is open.</summary>
    private int Lit => IsOpen ? (int)SendTo(list, Lb.GetCurSel, 0, 0) : current;

    /// <summary>Its list, made as it is first opened or asked for: a window of its own that comes up under the box.</summary>
    private void MakeList()
    {
        if (IsSimple || Desk.Of(list) is not null || DropWindow.Of(Window) is not { } made)
        {
            return;
        }
        (drop, made.IsKept) = (made, true);
        // The colors of its list are its own to say, which its program answers for the box.
        made.Told = (message, w, l) => message == Wm.ColorListBox ? Desk.Send(Window, message, w, l) : Answer(message, w, l) ?? 0;
        uint kind = Window.Has(ComboStyle.OwnerDrawnVariable) ? ListStyle.OwnerDrawnVariable : IsOwnerDrawn ? ListStyle.OwnerDrawn : 0;
        list = Make(made.Window, ListBox.OfCombo, ListId, Style.Border | Style.VerticalScroll | kind | (HasStrings ? ListStyle.HasStrings : 0) | ListStyle.NotWholeRows, Reads);
        SendTo(list, Wm.SetFont, FontHandle, 0);
        if (kind != ListStyle.OwnerDrawnVariable)
        {
            SendTo(list, Lb.SetItemHeight, 0, rowHeight);
        }
        foreach ((string text, nint data) in rows)
        {
            fixed (char* given = text)
            {
                SendTo(list, Lb.InsertString, -1, HasStrings ? (nint)given : data);
            }
        }
        if (Builtin.Of<ListBox>(Desk.Of(list)) is { } listed)
        {
            listed.Picked = Pick;
        }
        Desk.Send(Window, Wm.ParentNotify, WindowKeeper.Pair((int)Wm.Create, (int)ListId), list);
    }

    private void EndList()
    {
        if (drop is { } made)
        {
            Close(agreed: false);
            WindowKeeper.Destroy(made.Window);
            (drop, list) = (null, 0);
        }
    }

    /// <summary>Opens its list under it, the row lit that is chosen or that begins with what is typed. Its holder hears of it first, and may fill it or size it.</summary>
    /// <param name="byProgram">Whether its program opens it, by which the row is marked at once; for a person it is once the keys go from it.</param>
    private void Open(bool byProgram = false)
    {
        MakeList();
        if (IsSimple || IsOpen || drop is not { } under)
        {
            return;
        }
        Match();
        SendTo(list, Lb.SetCurSel, current, 0);
        Tell(ComboStyle.Opens);
        if (Window.Destroyed || Desk.Of(list) is not { } held)
        {
            return;
        }
        under.Window.Owner = Window.Top.Handle;
        Size room = RoomOf(held);
        WindowKeeper.Put(held, 0, new Rect(0, 0, room.Width, room.Height), Place.NoZOrder | Place.NoActivate);
        under.Fit(Window, room.Width, room.Height, 0);
        SendTo(list, Lb.SetTopIndex, Math.Max(0, current), 0);
        (agrees, kept) = (false, current);
        MarksRow(byProgram);
        under.Show(null, Closed);
        SelectAll();
        Repaint();
    }

    /// <summary>As wide as the box or as it is asked to be, and as high as its rows, thirty at most; one that may cut its rows, or whose rows differ, is as high as its
    /// holder has made it, its last row whole where none is to be cut.</summary>
    private Size RoomOf(Window held)
    {
        const int Edges = 2;
        int width = Math.Max(droppedWidth, Window.Bounds.Width), given = held.Bounds.Height, whole = 0;
        if (Window.Has(ComboStyle.NotWholeRows) && given > Edges)
        {
            return new Size(width, given);
        }
        bool differ = Window.Has(ComboStyle.OwnerDrawnVariable);
        for (int row = 0; row < Math.Min(rows.Count, mostShown); row++)
        {
            int high = differ ? (int)SendTo(list, Lb.GetItemHeight, row, 0) : rowHeight;
            if (differ && given > Edges && whole > 0 && whole + high > given - Edges)
            {
                break;
            }
            whole += high;
        }
        return new Size(width, Math.Max(whole, rowHeight) + Edges);
    }

    /// <summary>Closes its list: with the row lit in it taken, or with the row it told of last.</summary>
    private void Close(bool agreed)
    {
        if (!IsOpen)
        {
            return;
        }
        int lit = Lit, told = current;
        if (agreed)
        {
            Tell(ComboStyle.Agreed);
            if (lit != told)
            {
                Tell(ComboStyle.Agreed);
            }
        }
        (agrees, current) = (agreed, agreed ? lit : told);
        drop?.Close();
        if (agreed && lit != told)
        {
            Changed();
        }
    }

    /// <summary>Tells of another row; its words come in the field once its holder has heard of it.</summary>
    private void Changed()
    {
        Tell(ComboStyle.SelectionChanged);
        Show(current);
    }

    /// <summary>Its list is closed, by itself or by a press beside it.</summary>
    private void Closed()
    {
        if (!agrees)
        {
            if (Matching is >= 0 and int typed)
            {
                // What was typed takes the words of its row, but the row stays the one there was, as Windows has it, and is none where the keys went elsewhere.
                Show(typed);
                current = Desk.Focus == edit ? kept : -1;
            }
            SendTo(list, Lb.SetCurSel, current, 0);
            Tell(ComboStyle.Cancelled);
        }
        SelectAll();
        Repaint();
        Tell(ComboStyle.Closes);
    }

    /// <summary>A row a person let go of the mouse over, told of even where it is the one there was.</summary>
    private void Pick(int row)
    {
        Tell(ComboStyle.Agreed);
        (agrees, current) = (true, row);
        drop?.Close();
        Changed();
    }

    /// <summary>A row's words in its field, chosen; its holder is told of the row, not of the words.</summary>
    private void Show(int row)
    {
        string words = Holds(row) ? rows[row].Text : string.Empty;
        if (Written != words)
        {
            said = words;
            fixed (char* text = words)
            {
                SendTo(edit, Wm.SetText, 0, (nint)text);
            }
        }
        SelectAll();
        Repaint();
    }

    private void SelectAll()
    {
        if (edit != 0 && Desk.Focus == edit)
        {
            SendTo(edit, Em.SetSel, 0, -1);
        }
    }

    private string Written => Desk.Of(edit)?.Text ?? string.Empty;

    /// <summary>The first row that begins with what is typed in its field, where none is chosen.</summary>
    private int Matching
    {
        get
        {
            string typed = Written;
            return current >= 0 || typed.Length == 0 ? -1 : rows.FindIndex(row => row.Text.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase));
        }
    }

    /// <summary>Takes the row that begins with what is typed, telling nobody.</summary>
    private void Match()
    {
        if (Matching is >= 0 and int found)
        {
            current = found;
            Show(found);
        }
    }

    private static bool IsAlt => InputCalls.GetKeyState(VirtualKey.Alt) < 0;

    /// <summary>What it does with a key or a letter, given to its field first where it has one; whether it was for it.</summary>
    private bool TakeKey(uint message, int key)
    {
        bool isField = edit != 0;
        if (message == Wm.Char)
        {
            // A field's Enter and Escape close the list by the letter they type, and take no row.
            if (isField && IsOpen && key is VirtualKey.Enter or VirtualKey.Escape)
            {
                Close(agreed: false);
                return true;
            }
            if (!isField)
            {
                Find((char)key);
            }
            return !isField;
        }
        if (IsAlt ? key is VirtualKey.Up or VirtualKey.Down : key == VirtualKey.F4)
        {
            if (IsOpen)
            {
                Close(agreed: true);
            }
            else
            {
                Open();
            }
            return true;
        }
        if (!isField && IsOpen && key is VirtualKey.Enter or VirtualKey.Escape)
        {
            Close(agreed: key == VirtualKey.Enter);
            return true;
        }
        int page = Math.Max(1, (IsOpen || IsSimple ? Showing : mostShown) - 1), at = Lit;
        int? asked = key switch
        {
            VirtualKey.Up => at - 1, VirtualKey.Down => at + 1, VirtualKey.PageUp => at - page, VirtualKey.PageDown => at + page,
            VirtualKey.Left when !isField => at - 1, VirtualKey.Right when !isField => at + 1, VirtualKey.Home when !isField => 0, VirtualKey.End when !isField => rows.Count - 1, _ => null,
        };
        if (message == Wm.SystemKeyDown || asked is not { } to)
        {
            return false;
        }
        Go(Matching is >= 0 and int typed ? typed : to);
        return true;
    }

    /// <summary>How many whole rows its list shows.</summary>
    private int Showing => Desk.Of(list) is { } held ? held.Client.Height / Math.Max(1, rowHeight) : mostShown;

    private void MarksRow(bool marked)
    {
        if (Builtin.Of<ListBox>(Desk.Of(list)) is { } listed)
        {
            listed.IsMarked = marked;
        }
    }

    /// <summary>The keys go to a row: taken at once while the list is closed, and told of either way.</summary>
    private void Go(int to)
    {
        to = Math.Clamp(to, 0, Math.Max(0, rows.Count - 1));
        if (rows.Count == 0 || (to == Lit && to == current))
        {
            return;
        }
        current = to;
        MarksRow(IsOpen);
        SendTo(list, Lb.SetCurSel, to, 0);
        if (!IsOpen)
        {
            Tell(ComboStyle.Agreed);
        }
        Changed();
    }

    /// <summary>The next row that begins with a letter, round again from the top.</summary>
    private void Find(char typed)
    {
        if (typed <= ' ' || !HasStrings || rows.Count == 0)
        {
            return;
        }
        int at = Lit;
        int found = Enumerable.Range(1, rows.Count).Select(by => (at + by) % rows.Count).FirstOrDefault(row => rows[row].Text.StartsWith(typed.ToString(), StringComparison.CurrentCultureIgnoreCase), -1);
        if (found >= 0)
        {
            Go(found);
        }
    }

    /// <summary>What is typed belongs to no row until it is asked for; a list that shows has the row that begins so first, if it may.</summary>
    private void Typed()
    {
        kept = current >= 0 ? current : kept;
        current = -1;
        if (!IsOpen && !IsSimple)
        {
            return;
        }
        SendTo(list, Lb.SetCurSel, -1, 0);
        SendTo(list, Lb.SetTopIndex, Math.Max(0, Matching), 0);
    }

    /// <summary>A notch of the wheel is a key up or down on it, which the program hears as one; over an open list it scrolls that.</summary>
    private void Turn(nint w, nint l)
    {
        const int Notch = 120;
        if (IsOpen)
        {
            SendTo(list, Wm.MouseWheel, w, l);
            return;
        }
        for (turned += (short)(w >> 16); Math.Abs(turned) >= Notch; turned -= Math.Sign(turned) * Notch)
        {
            Desk.Send(Desk.Of(edit) ?? Window, Wm.KeyDown, turned > 0 ? VirtualKey.Up : VirtualKey.Down);
        }
    }

    private nint? Used(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.SetFocus when edit != 0:
                InputCalls.SetFocus(edit);
                SelectAll();
                return 0;
            case Wm.KillFocus when edit != 0 && w == edit:
                // They go on to its own field, which tells of them.
                return 0;
            case Wm.SetFocus or Wm.KillFocus:
                HasKeys(message == Wm.SetFocus);
                return 0;
            case Wm.GetDialogCode:
                const int WantsArrows = 0x1, WantsCharacters = 0x80;
                return WantsArrows | WantsCharacters;
            case Wm.Char when edit != 0:
                return null;
            // A program may send the box itself the arrows that go to its field otherwise.
            case Wm.KeyDown or Wm.SystemKeyDown or Wm.Char:
                return TakeKey(message, (int)w) ? 0 : null;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick when !IsSimple && (edit == 0 || IsOnArrow((short)l)):
                Open();
                return 0;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick:
                return 0;
            case Wm.MouseMove when IsOpen && Desk.Capture == Window.Handle && drop!.Window.IsAt(Desk.Mine.Input.At):
                // Dragged from the arrow into the list the mouse is the list's, where nothing was pressed: what it does there next chooses nothing.
                Desk.CaptureBy(0);
                return 0;
            case Wm.MouseWheel:
                Turn(w, l);
                return 0;
            case Wm.Destroy:
                EndList();
                return 0;
            default:
                return null;
        }
    }

    private bool IsOnArrow(int x) => ArrowOf(new Rect(0, 0, Client.Width, FieldHeight)) is var arrow && (IsTurned ? x < arrow.Right : x >= arrow.Left);

    private void HasKeys(bool has)
    {
        if (!has && !IsOpen && !IsSimple)
        {
            Tell(ComboStyle.Cancelled);
        }
        else if (!has)
        {
            Close(agreed: false);
        }
        Repaint();
        Tell(has ? ComboStyle.GotKeys : ComboStyle.LostKeys);
    }

    /// <summary>The text its holder gives its field, of which it is told nothing.</summary>
    private nint Write(nint text)
    {
        said = text == 0 ? string.Empty : new string((char*)text);
        return SendTo(edit, Wm.SetText, 0, text);
    }

    /// <summary>What its field tells it: the keys it got or lost, with which what was chosen in it goes, and what is typed.</summary>
    private void Hear(int told)
    {
        switch (told)
        {
            case EditStyle.GotKeys:
                HasKeys(true);
                break;
            case EditStyle.LostKeys:
                HasKeys(false);
                SendTo(edit, Em.SetSel, 0, 0);
                break;
            case EditStyle.Updated when Written != said:
                Typed();
                Tell(ComboStyle.EditUpdated);
                break;
            case EditStyle.Changed when Written != said:
                said = Written;
                Tell(ComboStyle.EditChanged);
                break;
        }
    }
}
