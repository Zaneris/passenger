using System.Runtime.InteropServices;

namespace Passenger.Tests.Forms;

/// <summary>What a window tells an X desktop of how it is to stand, which is the desktop's to keep to: none runs here.</summary>
internal sealed unsafe partial class XHands
{
    [LibraryImport(X)] private static partial int XGetWMNormalHints(nint display, nint window, nint* hints, nint* supplied);
    [LibraryImport(X)] private static partial int XGetTransientForHint(nint display, nint window, nint* owner);

    /// <summary>How small and how large the window says it may be made (WM_NORMAL_HINTS); 0 for a limit it names none of.</summary>
    public (int LeastWidth, int LeastHeight, int MostWidth, int MostHeight) Limits(string title)
    {
        const int Room = 20, Least = 1 << 4, Most = 1 << 5, FirstLeast = 4, FirstMost = 6;
        nint* hints = stackalloc nint[Room];
        new Span<nint>(hints, Room).Clear();
        nint supplied;
        if (XGetWMNormalHints(server, Named(title), hints, &supplied) == 0)
        {
            return default;
        }
        // XSizeHints: its flags are a long, and each number after them an int: x, y, width, height, and the limits.
        int* numbers = (int*)(hints + 1);
        (int Width, int Height) least = (hints[0] & Least) != 0 ? (numbers[FirstLeast], numbers[FirstLeast + 1]) : default, most = (hints[0] & Most) != 0 ? (numbers[FirstMost], numbers[FirstMost + 1]) : default;
        return (least.Width, least.Height, most.Width, most.Height);
    }

    /// <summary>Whether the window tells a desktop that it may be closed by its frame.</summary>
    public bool CanClose(string title) => Can(title, 1 << 5);

    /// <summary>Whether it tells it that it may be made small or large by it.</summary>
    public bool CanChange(string title) => Can(title, (1 << 3) | (1 << 4));

    /// <summary>Whether any of these is among the functions of its _MOTIF_WM_HINTS, all of which a window without them has.</summary>
    private bool Can(string title, nint functions)
    {
        const int Longs = 5;
        nint type, count, left;
        int format;
        nint* all = null;
        XGetWindowProperty(server, Named(title), XInternAtom(server, "_MOTIF_WM_HINTS", 0), 0, Longs, 0, 0, &type, &format, &count, &left, &all);
        bool can = all == null || count < Longs || (all[1] & functions) != 0;
        if (all != null)
        {
            XFree(all);
        }
        return can;
    }

    /// <summary>The title of the window it says it stands over (WM_TRANSIENT_FOR); null for none of the program's.</summary>
    public string? Over(string title)
    {
        nint told = 0;
        nint owner = XGetTransientForHint(server, Named(title), &told) == 0 ? 0 : told;
        return Titled().Where(each => each.Window == owner).Select(each => each.Told.Title).FirstOrDefault();
    }

    /// <summary>The color in the middle of the window's icon (_NET_WM_ICON: its width, its height and its pixels); null for no icon.</summary>
    public uint? IconColor(string title)
    {
        const int Head = 2, MostPixels = 512 * 512;
        nint type, count, left;
        int format;
        nint* all = null;
        XGetWindowProperty(server, Named(title), XInternAtom(server, "_NET_WM_ICON", 0), 0, MostPixels, 0, 0, &type, &format, &count, &left, &all);
        uint? color = count > Head && Head + (all[0] * all[1]) <= count ? (uint)all[Head + (all[1] / 2 * all[0]) + (all[0] / 2)] : null;
        if (all != null)
        {
            XFree(all);
        }
        return color;
    }
}
