namespace Passenger.Win32;

/// <summary>What a window wants of the keys while it is in a dialog (DLGC_).</summary>
internal static class DialogCode
{
    public const int Arrows = 0x1, Tabs = 0x2, All = 0x4, Characters = 0x80, DefaultButton = 0x10, OtherButton = 0x20, Radio = 0x40, Label = 0x100, Button = 0x2000;
}

/// <summary>The keys of a dialog, as Windows hands them round (IsDialogMessage), told of every message of it by the loop that has them: Tab and the
/// arrows go from control to control, Enter and Escape press its buttons, a letter chooses what it marks, unless the control that has the keys wants them.</summary>
internal static class DialogKeys
{
    /// <summary>Asks a dialog which of its buttons Enter presses (DM_GETDEFID).</summary>
    public const uint GetDefault = Wm.User;

    private const uint TabStop = 0x10000, Group = 0x20000;
    private const int Clicked = 0;

    /// <summary>Whether a message was one of a dialog's, which is then done with: its keys as the dialog has them, any other handed on.</summary>
    public static unsafe bool Take(Window dialog, Message message)
    {
        if (Desk.Of(message.Window) is not { } to || (to != dialog && !to.IsUnder(dialog)))
        {
            return false;
        }
        if (message is { Number: Wm.SystemKeyDown, W: VirtualKey.Alt })
        {
            Marks.Show(dialog, Marks.Letters);
        }
        int wants = message.Number is Wm.KeyDown or Wm.Char ? (int)Desk.Send(to, Wm.GetDialogCode, message.W, (nint)(&message)) : 0;
        bool taken = message.Number switch
        {
            Wm.KeyDown => (wants & DialogCode.All) == 0 && !IsDropped(to) && Pressed(dialog, to, (int)message.W, wants),
            Wm.Char => (wants & (DialogCode.All | DialogCode.Characters)) == 0 && (message.W == VirtualKey.Tab || ByLetter(dialog, to, (char)message.W)),
            Wm.SystemChar => ByLetter(dialog, to, (char)message.W),
            _ => false,
        };
        if (!taken)
        {
            MessageCalls.TranslateMessage(&message);
            MessageCalls.DispatchMessageW(&message);
        }
        return true;
    }

    /// <summary>Whether a combo box's list is down, which Enter and Escape close first; one whose list always stands open under it has none to close.</summary>
    private static bool IsDropped(Window window) =>
        new[] { window, window.Parent }.Any(each => each?.State is ComboBox && (each.Style & ComboStyle.KindMask) != ComboStyle.Simple && Desk.Send(each, Cb.GetDroppedState) != 0);

    private static bool Pressed(Window dialog, Window from, int key, int wants)
    {
        switch (key)
        {
            case VirtualKey.Tab when (wants & DialogCode.Tabs) == 0:
                Marks.Show(dialog, Marks.Focus);
                if (NextTab(dialog, from, back: Desk.Mine.Input.Ask(VirtualKey.Shift) < 0) is { } next)
                {
                    Go(dialog, next);
                }
                return true;
            case VirtualKey.Left or VirtualKey.Up or VirtualKey.Right or VirtualKey.Down when dialog.State is TaskDialog tasks:
                tasks.Step(key);
                return true;
            case VirtualKey.Left or VirtualKey.Up or VirtualKey.Right or VirtualKey.Down when (wants & DialogCode.Arrows) == 0:
                Marks.Show(dialog, Marks.Focus);
                if (NextOfGroup(dialog, from, back: key is VirtualKey.Left or VirtualKey.Up, labels: false) is { } beside)
                {
                    Go(dialog, beside);
                    if ((beside.Style & ButtonStyle.KindMask) == ButtonStyle.AutoRadio && CodeOf(beside, DialogCode.Radio) && Desk.Send(beside, Bm.GetCheck) == 0)
                    {
                        Desk.Send(beside, Bm.Click);
                    }
                }
                return true;
            case VirtualKey.Enter:
                Press(dialog, CodeOf(from, DialogCode.DefaultButton) ? from : Default(dialog), SystemDialog.Ok);
                return true;
            case VirtualKey.Escape:
                Press(dialog, Items(dialog).FirstOrDefault(each => each.Id == SystemDialog.Cancel), SystemDialog.Cancel);
                return true;
            default:
                return false;
        }
    }

    private static bool CodeOf(Window window, int code) => ((int)Desk.Send(window, Wm.GetDialogCode) & code) != 0;

    /// <summary>The button Enter presses from what is none itself: the one the dialog names, or OK.</summary>
    private static Window? Default(Window dialog)
    {
        const int IsOne = 0x534B;
        nint asked = Desk.Send(dialog, GetDefault);
        int id = (asked >> 16 & 0xFFFF) == IsOne ? (int)(asked & 0xFFFF) : SystemDialog.Ok;
        return Items(dialog).FirstOrDefault(each => each.Id == id);
    }

    /// <summary>A button pressed as a person would, told by its number where there is none; one that is off is not.</summary>
    private static void Press(Window dialog, Window? button, int id)
    {
        if (button is null || button.IsEnabled)
        {
            Desk.Send(dialog, Wm.Command, WindowKeeper.Pair((int)(button?.Id ?? id), Clicked), button?.Handle ?? 0);
        }
    }

    /// <summary>Gives a control the keys: an edit box with all its text chosen, a push button as the one Enter presses then.</summary>
    public static void Go(Window dialog, Window to)
    {
        const int SelectsAll = 0x8;
        bool isPush = CodeOf(to, DialogCode.DefaultButton | DialogCode.OtherButton);
        Window? first = isPush ? to : Default(dialog);
        foreach (Window button in Items(dialog).Where(each => each.State is not TaskToggle && CodeOf(each, DialogCode.DefaultButton | DialogCode.OtherButton)))
        {
            bool isLink = (button.Style & ButtonStyle.KindMask) is ButtonStyle.Link or ButtonStyle.DefaultLink;
            uint kind = button == first ? isLink ? ButtonStyle.DefaultLink : ButtonStyle.DefaultPush : isLink ? ButtonStyle.Link : ButtonStyle.Push;
            if ((button.Style & ButtonStyle.KindMask) != kind)
            {
                Desk.Send(button, Bm.SetStyle, (nint)((button.Style & ~ButtonStyle.KindMask & 0xFFFF) | kind), 1);
            }
        }
        Desk.FocusOn(to.Handle);
        if (CodeOf(to, SelectsAll))
        {
            Desk.Send(to, Em.SetSel, 0, -1);
        }
        (dialog.State as TaskDialog)?.Show(to);
    }

    private static bool ByLetter(Window dialog, Window from, char letter)
    {
        Window[] items = [.. Items(dialog).Where(IsUsable)];
        int at = Array.IndexOf(items, PartOf(dialog, from));
        // From the control after the one with the keys, so one letter goes round those that share it.
        for (int i = 1; i <= items.Length; i++)
        {
            Window each = items[(at + i) % items.Length];
            if (!HasLetter(each.Text, letter) || (each.State is not null and not (PushButton or StaticText)))
            {
                continue;
            }
            if (CodeOf(each, DialogCode.Label))
            {
                if (NextTab(dialog, each, back: false) is { } named)
                {
                    Go(dialog, named);
                }
            }
            else
            {
                if (!CodeOf(each, DialogCode.DefaultButton | DialogCode.OtherButton))
                {
                    Desk.FocusOn(each.Handle);
                }
                Desk.Send(each, Bm.Click);
            }
            return true;
        }
        return false;
    }

    private static bool HasLetter(string text, char letter)
    {
        for (int i = 0; i < text.Length - 1; i++)
        {
            if (text[i] == '&' && text[++i] != '&')
            {
                return char.ToUpperInvariant(text[i]) == char.ToUpperInvariant(letter);
            }
        }
        return false;
    }

    private static bool IsUsable(Window item) => item.Has(Style.Visible) && item.IsEnabled;

    /// <summary>What stands in a dialog in its order, a window that holds controls of its own (WS_EX_CONTROLPARENT) giving way to those.</summary>
    private static IEnumerable<Window> Items(Window holder) =>
        holder.Children.ToArray().SelectMany(child => (child.ExtendedStyle & ExtendedStyle.ControlParent) != 0 ? IsUsable(child) ? Items(child) : [] : [child]);

    /// <summary>The item of a dialog a window is or stands in: a combo box for its edit box.</summary>
    private static Window? PartOf(Window dialog, Window? within)
    {
        while (within is not null && within != dialog && within.Parent is { } holder && holder != dialog && (holder.ExtendedStyle & ExtendedStyle.ControlParent) == 0)
        {
            within = holder;
        }
        return within;
    }

    /// <summary>The item Tab goes to; from none, the first.</summary>
    public static Window? NextTab(Window dialog, Window? from, bool back)
    {
        Window[] items = [.. Items(dialog)];
        int at = Array.IndexOf(items, PartOf(dialog, from));
        // Windows has none before no item.
        return at < 0 && back ? null : Next(items, at, back, each => IsUsable(each) && each.Has(TabStop));
    }

    /// <summary>The item the arrows go to: the next of those from one that begins a group (WS_GROUP) to before the next that does, round and round.</summary>
    public static Window? NextOfGroup(Window dialog, Window? from, bool back, bool labels = true)
    {
        Window[] group = GroupOf([.. Items(dialog)], PartOf(dialog, from));
        return Next(group, Array.IndexOf(group, PartOf(dialog, from)), back, each => IsUsable(each) && (labels || !CodeOf(each, DialogCode.Label)));
    }

    /// <summary>Those of a window's items that stand in one group with it, itself among them; none where it is none of them.</summary>
    public static Window[] GroupOf(IReadOnlyList<Window> items, Window? within)
    {
        int at = within is null ? -1 : items.ToList().IndexOf(within);
        if (at < 0)
        {
            return [];
        }
        int first = at, end = at + 1;
        while (first > 0 && !items[first].Has(Group))
        {
            first--;
        }
        while (end < items.Count && !items[end].Has(Group))
        {
            end++;
        }
        return [.. items.Skip(first).Take(end - first)];
    }

    private static Window? Next(Window[] items, int from, bool back, Func<Window, bool> fits)
    {
        for (int i = 1; i <= items.Length; i++)
        {
            int at = back ? (Math.Max(from, 0) - i + (2 * items.Length)) % items.Length : (from + i) % items.Length;
            if (fits(items[at]))
            {
                return items[at];
            }
        }
        return null;
    }
}
