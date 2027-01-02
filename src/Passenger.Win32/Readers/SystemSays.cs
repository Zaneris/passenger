using System.Globalization;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What the system says of its own windows to who reads the screen, where the program says nothing: those of a message box or a dialog, and what it adds to
/// what Windows Forms says of its own.</summary>
internal static class SystemSays
{
    /// <summary>One of a program's windows by its class and style; its words are the window's own, and an edit box's or a list's name the label's before it.</summary>
    public static Said Of(Window window, SaidKey key, Rect screen)
    {
        int kind = KindOf(window);
        bool isNamedBeside = kind is SaidKinds.Edit or SaidKinds.List or SaidKinds.ComboBox;
        SaidStates states = StateOf(window, 0) ?? 0;
        return new Said(key, kind, Spoken(isNamedBeside ? Before(window)?.Text ?? string.Empty : window.Text))
        {
            Value = (states & SaidStates.Protected) != 0 ? null : ValueOf(window), States = states, Place = new Rect(0, 0, window.Bounds.Width, window.Bounds.Height).Offset(window.Corner.X - screen.Left, window.Corner.Y - screen.Top),
            Help = HelpOf(window, kind),
        };
    }

    /// <summary>What a reader hears after a button's name: its own note, and what the box it stands in says.</summary>
    private static string HelpOf(Window window, int kind)
    {
        string note = window.State is PushButton { Note: var own } ? own.ReplaceLineEndings(" ") : string.Empty;
        string said = kind != SaidKinds.Button ? string.Empty : window.Parent?.State switch { MessageBox => Words(window.Parent), TaskDialog dialog => dialog.Said, _ => string.Empty };
        return note.Length == 0 || said.Length == 0 ? note + said : $"{note} {said}";
    }

    private static int KindOf(Window window) => window.State switch
    {
        PushButton => (window.Style & ButtonStyle.KindMask) switch
        {
            ButtonStyle.CheckBox or ButtonStyle.AutoCheckBox or ButtonStyle.ThreeState or ButtonStyle.AutoThreeState => SaidKinds.CheckBox, ButtonStyle.Radio or ButtonStyle.AutoRadio => SaidKinds.Radio, ButtonStyle.Group => SaidKinds.Group,
            _ => SaidKinds.Button,
        },
        TaskToggle => SaidKinds.Button, TaskWords words => words.HasLinks ? SaidKinds.Link : SaidKinds.Text,
        StaticText => (window.Style & StaticText.KindMask) == StaticText.Icon ? SaidKinds.Image : SaidKinds.Text, EditBox => SaidKinds.Edit, ListBox or ListView => SaidKinds.List, ComboBox => SaidKinds.ComboBox, TreeView => SaidKinds.Tree,
        TabStrip => SaidKinds.Tab, ProgressBar => SaidKinds.ProgressBar, TrackBar => SaidKinds.Slider, ScrollBarControl => SaidKinds.ScrollBar, _ => window.Parent is null ? SaidKinds.Window : SaidKinds.Pane,
    };

    /// <summary>What a window is by its older numbers (ROLE_SYSTEM_), or one of the rows of a list box or a strip of tabs by its number from 1; null for one there isn't.</summary>
    public static int? RoleOf(Window window, int row)
    {
        const int Client = 0xA, ListItem = 0x22, PageTab = 0x25, Graphic = 0x28;
        const uint DrawsItself = 0xD;
        if (row == 0 && window.State is StaticText && (window.Style & StaticText.KindMask) == DrawsItself)
        {
            return Graphic;
        }
        return row > 0 ? StateOf(window, row) is null ? null : window.State is TabStrip ? PageTab : ListItem : KindOf(window) switch
        {
            SaidKinds.ScrollBar => 0x3, SaidKinds.Group => 0x14, SaidKinds.List => 0x21, SaidKinds.Tree => 0x23, SaidKinds.Image => 0x28, SaidKinds.Text => 0x29, SaidKinds.Link => 0x1E, SaidKinds.Edit => 0x2A, SaidKinds.Button => 0x2B, SaidKinds.CheckBox => 0x2C,
            SaidKinds.Radio => 0x2D, SaidKinds.ComboBox => 0x2E, SaidKinds.ProgressBar => 0x30, SaidKinds.Slider => 0x33, SaidKinds.Tab => 0x3C, _ => Client,
        };
    }

    /// <summary>What the system itself calls a button or a text: what it says, without the mark of the letter that leads there.</summary>
    public static string? NameOf(Window window) => window.State is PushButton or StaticText && window.Text.Length > 0 ? Spoken(window.Text) : null;

    /// <summary>The keys that lead to one, by the letter marked in what it says.</summary>
    public static string? ShortcutOf(Window window)
    {
        string words = window.State is PushButton or StaticText ? window.Text.Replace("&&", string.Empty, StringComparison.Ordinal) : string.Empty;
        int mark = words.IndexOf('&', StringComparison.Ordinal);
        return mark >= 0 && mark + 1 < words.Length ? $"Alt+{char.ToLower(words[mark + 1], CultureInfo.CurrentCulture)}" : null;
    }

    /// <summary>What a window holds: its words where a person writes or chooses them, or how far along it is, in hundredths.</summary>
    public static string? ValueOf(Window window) => window.State switch
    {
        EditBox or ComboBox => WordsOf(window), ProgressBar bar => string.Create(CultureInfo.InvariantCulture, $"{bar.Percent}%"), TrackBar slider => slider.Percent.ToString(CultureInfo.InvariantCulture),
        ScrollBarControl { Bar: var bar } => Percent(bar.Least, bar.Last, bar.Position).ToString(CultureInfo.InvariantCulture), _ => null,
    };

    public static int Percent(int least, int most, int at) => most <= least ? 0 : (int)((at - (long)least) * 100 / ((long)most - least));

    private static unsafe string WordsOf(Window window)
    {
        char[] words = new char[(int)Desk.Send(window, Wm.GetTextLength) + 1];
        fixed (char* into = words)
        {
            return new string(words, 0, Math.Clamp((int)Desk.Send(window, Wm.GetText, words.Length, (nint)into), 0, words.Length - 1));
        }
    }

    /// <summary>How a window stands, or one of its rows by its number from 1; null for one there isn't.</summary>
    public static SaidStates? StateOf(Window window, int row)
    {
        int kind = KindOf(window);
        SaidStates off = window.IsEnabled ? 0 : SaidStates.Unavailable;
        if (row > 0)
        {
            return RowAt(window, row - 1) is { } place ? off | RowState(window, row - 1, place) : null;
        }
        nint mark = kind is SaidKinds.CheckBox or SaidKinds.Radio ? Desk.Send(window, Bm.GetCheck) : 0;
        return off | (Desk.Focus == window.Handle ? SaidStates.Focused : 0) | (window.IsVisible ? 0 : SaidStates.Invisible) | (mark == 1 ? SaidStates.Checked : mark == 2 ? SaidStates.Mixed : 0)
            | (kind is SaidKinds.Text or SaidKinds.Image or SaidKinds.Group ? 0 : SaidStates.Focusable) | (kind is SaidKinds.Text or SaidKinds.ProgressBar || (kind == SaidKinds.Edit && window.Has(EditStyle.ReadOnly)) ? SaidStates.ReadOnly : 0)
            | (kind == SaidKinds.Edit && window.Has(EditStyle.Password) ? SaidStates.Protected : 0)
            | (window.State is TaskToggle toggle ? toggle.IsOpen ? SaidStates.Expanded : SaidStates.Collapsed : 0)
            | (kind != SaidKinds.ComboBox || (window.Style & ComboStyle.KindMask) == ComboStyle.Simple ? 0 : Desk.Send(window, Cb.GetDroppedState) != 0 ? SaidStates.Expanded : SaidStates.Collapsed);
    }

    /// <summary>Where a row of a list box or a strip of tabs is in its window's client area; null for one there isn't.</summary>
    public static unsafe Rect? RowAt(Window window, int index)
    {
        (uint count, uint where) = window.State switch { ListBox => (Lb.GetCount, Lb.GetItemRect), TabStrip => (Tcm.GetItemCount, Tcm.GetItemRect), _ => (0u, 0u) };
        if (count == 0 || index < 0 || index >= Desk.Send(window, count))
        {
            return null;
        }
        Rect place = default;
        Desk.Send(window, where, index, (nint)(&place));
        return place;
    }

    private static SaidStates RowState(Window list, int index, Rect place)
    {
        bool isTab = list.State is TabStrip, isChosen = isTab ? Desk.Send(list, Tcm.GetCurSel) == index : Desk.Send(list, Lb.GetSel, index) > 0;
        bool isSeen = place.Bottom > 0 && place.Top < list.Client.Height && place.Right > 0 && place.Left < list.Client.Width, hasKeys = Desk.Focus == list.Handle && (isTab ? isChosen : Desk.Send(list, Lb.GetCaretIndex) == index);
        return SaidStates.Focusable | SaidStates.Selectable | (isChosen ? SaidStates.Selected : 0) | (hasKeys ? SaidStates.Focused : 0) | (isSeen ? 0 : SaidStates.Invisible | SaidStates.Offscreen);
    }

    /// <summary>What a message box says, which a reader hears with the button that has the keys.</summary>
    private static string Words(Window box) => string.Join(' ', box.Children.Where(part => part.State is StaticText && part.Text.Length > 0).Select(part => part.Text.ReplaceLineEndings(" ")));

    /// <summary>The label that stands before a window among those round it.</summary>
    private static Window? Before(Window window) => window.Parent?.Children.TakeWhile(each => each != window).LastOrDefault(each => each.IsVisible) is { State: StaticText } label ? label : null;

    /// <summary>Words without the mark of the letter that leads there.</summary>
    private static string Spoken(string words) => words.Replace("&&", "\0", StringComparison.Ordinal).Replace("&", string.Empty, StringComparison.Ordinal).Replace('\0', '&');

    public static bool Do(Window window, SaidDeed deed, string value)
    {
        switch (deed)
        {
            case SaidDeed.Press when window.State is PushButton or TaskToggle or TaskWords { HasLinks: true }:
                Desk.Send(window, Bm.Click);
                return true;
            case SaidDeed.Write when window.State is EditBox && (window.Style & EditStyle.ReadOnly) == 0:
                nint words = Marshal.StringToHGlobalUni(value);
                Desk.Send(window, Wm.SetText, 0, words);
                Marshal.FreeHGlobal(words);
                return true;
            default:
                return deed == SaidDeed.Focus;
        }
    }
}
