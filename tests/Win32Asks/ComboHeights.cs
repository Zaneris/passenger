using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>How high a combo box says that its field is (CB_GETITEMHEIGHT), is itself and has its edit box and its list, as it is made and once its program gave it a height, a font or a size:
/// Windows Forms' newest look takes what is around the field from the difference.</summary>
internal static unsafe class ComboHeights
{
    private const uint SetItemHeight = 0x153, GetItemHeight = 0x154, SetFont = 0x30, Visible = 0x50000000, Scrolls = 0x00200000, StaysPut = 0x2 | 0x4 | 0x10;
    private const int Field = -1;

    [StructLayout(LayoutKind.Sequential)]
    private struct Described
    {
        public uint Size;
        public RECT Item, Button;
        public uint ButtonState;
        public nint Combo, Edit, List;
    }

    public static void Ask()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(500, 400) };
        form.Show();
        foreach (float size in new[] { 8.25f, 9f, 11f, 14f })
        {
            foreach ((string kind, uint style) in new[] { ("simple", 1u), ("typed in", 2u), ("only chosen from", 3u) })
            {
                using Font font = new("Segoe UI", size), other = new("Segoe UI", size + 4);
                nint first = font.ToHfont(), larger = other.ToHfont();
                nint combo = CreateWindowExW(0, "COMBOBOX", string.Empty, Visible | Scrolls | style, 10, 10, 120, 100, form.Handle, 5, 0, 0);
                string called = FormattableString.Invariant($"{kind}, Segoe UI {size}");
                SendMessageW(combo, SetFont, first, 1);
                Tell($"{called}: as made", combo);
                foreach (int height in new[] { 10, 17, 22, 40 })
                {
                    nint answer = SendMessageW(combo, SetItemHeight, Field, height);
                    Tell($"{called}: a field of {height}, answered {answer}", combo);
                }
                foreach ((int width, int height) in new[] { (130, 46), (130, 46), (130, 60), (130, 30), (140, 200) })
                {
                    SendMessageW(combo, SetItemHeight, Field, 40);
                    SetWindowPos(combo, 0, 0, 0, width, height, StaysPut);
                    Tell($"{called}: a field of 40, then sized {width},{height}", combo);
                }
                SetWindowPos(combo, 0, 30, 30, 0, 0, 0x1 | 0x4 | 0x10);
                Tell($"{called}: moved", combo);
                SetWindowPos(combo, 0, 0, 0, 150, 90, StaysPut);
                Tell($"{called}: sized 150,90", combo);
                SendMessageW(combo, SetItemHeight, 0, 30);
                Tell($"{called}: rows of 30", combo);
                SendMessageW(combo, SetFont, larger, 1);
                Tell($"{called}: in a larger font", combo);
                DestroyWindow(combo);
                DeleteObject(first);
                DeleteObject(larger);
            }
        }
    }

    private static void Tell(string asked, nint combo)
    {
        Described into = new() { Size = (uint)sizeof(Described) };
        GetComboBoxInfo(combo, &into);
        RECT whole;
        GetWindowRect(combo, &whole);
        string list = into.List != 0 && GetParent(into.List) == combo ? Within(combo, into.List) : "apart";
        Program.Tell(asked, $"field {SendMessageW(combo, GetItemHeight, Field, 0)}, rows {SendMessageW(combo, GetItemHeight, 0, 0)}, whole {whole.Right - whole.Left},{whole.Bottom - whole.Top}, " +
            $"words {Of(into.Item)}, edit {Within(combo, into.Edit)}, list {list}");
    }

    private static string Of(RECT at) => $"{at.Left},{at.Top},{at.Right},{at.Bottom}";

    private static string Within(nint combo, nint child)
    {
        if (child == 0 || child == combo)
        {
            return "none";
        }
        RECT at;
        GetWindowRect(child, &at);
        MapWindowPoints(0, combo, (POINT*)&at, 2);
        return Of(at);
    }
}
