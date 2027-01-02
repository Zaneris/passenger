using Passenger.FormsWindows;
using Passenger.Win32;

namespace FormsUnseen;

/// <summary>A notification area nobody sees: what a program shows there and tells, for the pipe to ask of, and its presses, for the pipe to
/// make.</summary>
internal sealed class Icons : TrayIcons
{
    private readonly List<ShownIcon> shown = [];
    private readonly List<ShownNote> notes = [];
    private volatile bool isThere = true;

    public static Icons Held { get; } = new();

    /// <summary>macOS's own, beside, which nobody sees either.</summary>
    public MacUnseenIcons? Mac { get; } = OperatingSystem.IsMacOS() ? new MacUnseenIcons() : null;

    public override bool IsThere => isThere;

    public override void Put(ShownIcon icon)
    {
        shown.RemoveAll(each => each.Key == icon.Key);
        shown.Add(icon);
        Mac?.Put(icon);
    }

    public override void End(IconKey icon)
    {
        shown.RemoveAll(each => each.Key == icon);
        Mac?.End(icon);
    }

    /// <summary>Whether what an icon tells is shown as on a Mac, where nobody sees it, or as pressed at once.</summary>
    public bool TellsAsAMac { get; set; }

    public override void Note(ShownNote note)
    {
        if (TellsAsAMac && Mac is { } mac)
        {
            mac.Note(note);
            return;
        }
        notes.Add(note);
        Heard.OfNote(note.From, NoteEvent.Shown);
        Heard.OfNote(note.From, NoteEvent.Clicked);
    }

    public string Said() => $"{string.Join(',', shown.Select(icon => $"{icon.Tip} {icon.Picture?.Width}x{icon.Picture?.Height}"))};{string.Join(',', notes.Select(note => $"{note.Kind} {note.Title}: {note.Text}"))}";

    public string Press(PointerButton button, bool twice, Passenger.Win32.Point at)
    {
        if (shown.Count == 0)
        {
            return "no icon is there";
        }
        Heard.IconPressed(shown[^1].Key, button, twice, at);
        return "done";
    }

    /// <summary>The last icon's own menu as a panel that shows menus itself reads it: what holds rows by brackets, a greyed one by a dash.</summary>
    public async Task<string> RowsAsync() => Written(await Tray.MenuAsync(shown[^1].Key, opens: 0) ?? []);

    public async Task<string> ChooseAsync(string text)
    {
        Tray.Choose(shown[^1].Key, await NumberAsync(text));
        return "done";
    }

    /// <summary>The number of one of its rows, as a panel keeps it while the menu is open.</summary>
    public async Task<int> NumberAsync(string text) => All(await Tray.MenuAsync(shown[^1].Key, opens: null) ?? []).First(row => row.Text == text).Id;

    /// <summary>The rows once the menu of one of them opens.</summary>
    public async Task<string> OpenAsync(string text) => Written(await Tray.MenuAsync(shown[^1].Key, await NumberAsync(text)) ?? []);

    /// <summary>A press on a row, by its number, of the icon that says this.</summary>
    public string PressRow(string tip, int number)
    {
        Tray.Choose(shown.First(icon => icon.Tip == tip).Key, number);
        return "done";
    }

    private static string Written(IEnumerable<IconMenuRow> rows) => string.Join(',', rows.Select(row =>
        $"{(row.IsLine ? "line" : row.Text)}{(row.IsEnabled ? "" : "-")}{(row.IsChecked is { } isChecked ? isChecked ? "+" : "0" : "")}{(row.Rows.Count > 0 ? $"[{Written(row.Rows)}]" : "")}"));

    private static IEnumerable<IconMenuRow> All(IEnumerable<IconMenuRow> rows) => rows.SelectMany(row => All(row.Rows).Prepend(row));

    public void Come(bool there)
    {
        isThere = there;
        shown.Clear();
        Heard.IconsCame();
    }
}
