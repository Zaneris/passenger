using System.Globalization;

namespace Passenger.Win32;

/// <summary>user32's functions for a dialog's items, by their numbers, and for its keys: a program's own loop hands them its messages.</summary>
[Answers]
internal static unsafe class DialogCalls
{
    [HandsOn]
    public static int IsDialogMessageW(nint dialog, Message* message) => message != null && Desk.Of(dialog) is { } holder && DialogKeys.Take(holder, *message) ? 1 : 0;

    public static nint GetNextDlgTabItem(nint dialog, nint from, int back) => Desk.Of(dialog) is { } holder ? DialogKeys.NextTab(holder, Desk.Of(from), back != 0)?.Handle ?? 0 : 0;

    public static nint GetNextDlgGroupItem(nint dialog, nint from, int back) => Desk.Of(dialog) is { } holder ? DialogKeys.NextOfGroup(holder, Desk.Of(from), back != 0)?.Handle ?? 0 : 0;

    private static nint Item(nint dialog, int id) => WindowCalls.GetDlgItem(dialog, id);

    public static int GetDlgCtrlID(nint window) => (int)(Desk.Of(window)?.Id ?? 0);

    public static nint SendDlgItemMessageW(nint dialog, int id, uint message, nint w, [HasText] nint l) => Item(dialog, id) is not 0 and nint item ? MessageCalls.SendMessageW(item, message, w, l) : 0;

    public static int CheckDlgButton(nint dialog, int id, uint check)
    {
        SendDlgItemMessageW(dialog, id, Bm.SetCheck, (nint)check, 0);
        return Item(dialog, id) != 0 ? 1 : 0;
    }

    public static uint IsDlgButtonChecked(nint dialog, int id) => (uint)SendDlgItemMessageW(dialog, id, Bm.GetCheck, 0, 0);

    public static int CheckRadioButton(nint dialog, int first, int last, int chosen)
    {
        for (int id = first; id <= last; id++)
        {
            CheckDlgButton(dialog, id, id == chosen ? 1u : 0u);
        }
        return 1;
    }

    /// <summary>The number an item's text says, and whether it is one: what stands before a letter is still read, and said not to be.</summary>
    public static uint GetDlgItemInt(nint dialog, int id, int* read, int signed)
    {
        (uint number, bool isOne) = NumberIn(Desk.Of(Item(dialog, id))?.Text ?? string.Empty, signed != 0);
        if (read != null)
        {
            *read = isOne ? 1 : 0;
        }
        return number;
    }

    public static int SetDlgItemInt(nint dialog, int id, uint number, int signed)
    {
        fixed (char* text = signed != 0 ? ((int)number).ToString(CultureInfo.InvariantCulture) : number.ToString(CultureInfo.InvariantCulture))
        {
            return ByHandWindowCalls.SetDlgItemTextW(dialog, id, text);
        }
    }

    internal static (uint Number, bool IsOne) NumberIn(string text, bool signed)
    {
        string trimmed = text.TrimStart();
        bool isNegative = signed && trimmed.StartsWith('-');
        string digits = new([.. trimmed.Skip(isNegative ? 1 : 0).TakeWhile(char.IsAsciiDigit)]);
        bool isWhole = digits.Length > 0 && digits.Length + (isNegative ? 1 : 0) == trimmed.Length;
        // The least number of all has no positive of its own: Windows gives it, and says it could not be read.
        return !ulong.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out ulong number) || number > (signed ? int.MaxValue + (isNegative ? 1ul : 0) : uint.MaxValue)
            ? (0, false) : ((uint)(isNegative ? -(long)number : (long)number), isWhole && !(isNegative && number > int.MaxValue));
    }
}
