namespace Passenger.Win32;

/// <summary>The menu a right press in a text box brings, or the keys for it, where the app gives none of its own, which gets the message for it first.</summary>
internal unsafe partial class EditBox
{
    /// <summary>Whether it has one: a box of rich text has none on Windows.</summary>
    protected virtual bool HasMenu => true;

    /// <summary>Offers what can be done with the text now, and does what is taken by the message for it, as a masked box takes those itself.</summary>
    /// <param name="where">The point pressed, on the screen; -1 by the keys, which have it come from the middle of the box.</param>
    private void Offer(nint where)
    {
        const uint Off = SystemMenu.Gray | SystemMenu.Off;
        bool isChosen = start < end, byKeys = (int)where == -1;
        SystemMenu menu = new();
        menu.Items.AddRange([Item(BoxWords.TextUndo, Wm.Undo, change is not null && !ReadOnly), Line(),
            Item(BoxWords.TextCut, Wm.Cut, isChosen && !IsSecret && !ReadOnly), Item(BoxWords.TextCopy, Wm.Copy, isChosen && !IsSecret), Item(BoxWords.TextPaste, Wm.Paste, !ReadOnly && Clip.Text is { Length: > 0 }),
            Item(BoxWords.TextDelete, Wm.Clear, isChosen && !IsSecret && !ReadOnly), Line(), Item(BoxWords.TextSelectAll, Em.SetSel, end - start < Text.Length)]);
        Point corner = Window.ClientCorner;
        int taken = WindowMenu.Take(Window, menu, byKeys ? new Point(corner.X + (Client.Width / 2), corner.Y + (Client.Height / 2)) : new Point((short)where, (short)(where >> 16)), byKeys);
        if (taken != 0 && !Window.Destroyed)
        {
            Desk.Send(Window, (uint)taken, 0, taken == Em.SetSel ? -1 : 0);
        }

        static SystemMenu.Item Item(string words, uint does, bool can) => new(can ? 0 : Off, (nint)does, BoxWords.Of(words));

        static SystemMenu.Item Line() => new(SystemMenu.Line | Off, 0, string.Empty);
    }
}
