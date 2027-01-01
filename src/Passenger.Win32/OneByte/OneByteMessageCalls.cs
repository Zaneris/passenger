namespace Passenger.Win32;

/// <summary>Messages sent by a program that means letters of one byte: a text that goes with one is read and given as such, and whatever else an address or a number there
/// stands for goes as it is.</summary>
[Answers]
internal static unsafe class OneByteMessageCalls
{
    [HandsOn]
    public static nint SendMessageA(nint handle, uint message, nint w, [HasText] nint l)
    {
        if (l == 0 || !IsText(handle, message))
        {
            return MessageCalls.SendMessageW(handle, message, w, l);
        }
        byte* text = (byte*)l;
        switch (message)
        {
            case Wm.GetText:
                return OneByte.Fill(text, (int)Math.Clamp(w, 0, int.MaxValue), (made, room) => (int)MessageCalls.SendMessageW(handle, message, room, (nint)made));
            case Em.GetLine:
                return Line(handle, w, text);
            case Lb.GetText or Cb.GetText:
                // The program has asked how long it is, and made room for its end.
                int length = (int)MessageCalls.SendMessageW(handle, message == Lb.GetText ? Lb.GetTextLen : Cb.GetTextLen, w, 0);
                return length < 0 ? length : OneByte.Fill(text, length + 1, (made, _) => (int)MessageCalls.SendMessageW(handle, message, w, (nint)made));
            default:
                using (Lent given = Lent.Of(text))
                {
                    return MessageCalls.SendMessageW(handle, message, w, (nint)given.At);
                }
        }
    }

    /// <summary>A line of a box, whose room is said where its text goes, and which gets no end.</summary>
    private static nint Line(nint handle, nint line, byte* into)
    {
        ushort room = *(ushort*)into;
        char[] letters = new char[Math.Max(room, (ushort)1)];
        fixed (char* made = letters)
        {
            made[0] = (char)room;
            int length = (int)MessageCalls.SendMessageW(handle, Em.GetLine, line, (nint)made);
            OneByte.Write(letters.AsSpan(0, Math.Min(length, room)), new Span<byte>(into, room));
            return length;
        }
    }

    /// <summary>Whether a text goes with a message. A list the program draws itself has only what it was given in place of texts, unless it says it has those.</summary>
    private static bool IsText(nint handle, uint message)
    {
        const uint SettingChange = 0x1A;
        switch (message)
        {
            case Wm.SetText or Wm.GetText or SettingChange or Em.GetLine or Em.ReplaceSel:
                return true;
            case Lb.AddString or Lb.InsertString or Lb.GetText or Lb.FindString or Lb.FindStringExact or Lb.SelectString:
                return Has(ListStyle.OwnerDrawn | ListStyle.OwnerDrawnVariable, ListStyle.HasStrings);
            case Cb.AddString or Cb.InsertString or Cb.GetText or Cb.FindString or Cb.FindStringExact or Cb.SelectString:
                return Has(ComboStyle.OwnerDrawn | ComboStyle.OwnerDrawnVariable, ComboStyle.HasStrings);
            default:
                return false;
        }

        bool Has(uint drawn, uint strings) => Desk.Of(handle) is { } window && ((window.Style & drawn) == 0 || (window.Style & strings) != 0);
    }

    public static nint SendDlgItemMessageA(nint dialog, int id, uint message, nint w, [HasText] nint l) => WindowCalls.GetDlgItem(dialog, id) is not 0 and nint item ? SendMessageA(item, message, w, l) : 0;

    public static nint SendMessageTimeoutA(nint handle, uint message, nint w, [HasText] nint l, uint flags, uint timeout, nint* answer)
    {
        if (Desk.Of(handle) is null)
        {
            return 0;
        }
        nint answered = SendMessageA(handle, message, w, l);
        if (answer != null)
        {
            *answer = answered;
        }
        return 1;
    }

    public static int SendMessageCallbackA(nint handle, uint message, nint w, [HasText] nint l, delegate* unmanaged<nint, uint, nint, nint, void> told, nint data)
    {
        if (Desk.Of(handle) is null)
        {
            return 0;
        }
        MessageCalls.TellAnswer(handle, message, SendMessageA(handle, message, w, l), told, data);
        return 1;
    }
}
