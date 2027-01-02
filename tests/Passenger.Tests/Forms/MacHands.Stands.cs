namespace Passenger.Tests.Forms;

/// <summary>A window's buttons at the left of its title bar, and the ways macOS has of making it large and itself again.</summary>
internal sealed partial class MacHands
{
    private const string Minimizes = "AXMinimizeButton", FullScreen = "AXFullScreen", InDock = "AXMinimized";

    /// <summary>Whether a press on the window's minimize button, or on its green one, does anything.</summary>
    public (bool Minimizes, bool Enlarges) CanPress(string title)
    {
        nint window = Named(title);
        return (Can(Of(window, Minimizes)), Can(Green(window)));
    }

    /// <summary>Whether a press on the window's red button does anything.</summary>
    public bool CanClose(string title) => Can(Of(Named(title), "AXCloseButton"));

    private static bool Can(nint button) => button != 0 && Of(button, "AXEnabled") is not 0 and nint enabled && CFBooleanGetValue(enabled) != 0;

    /// <summary>The green button, which has a window alone on the screen, or with Option held makes it large among the others.</summary>
    private static nint Green(nint window) => Of(window, "AXFullScreenButton") is not 0 and nint button ? button : Of(window, "AXZoomButton");

    private static bool Is(nint window, string state) => Of(window, state) is not 0 and nint does && CFBooleanGetValue(does) != 0;

    /// <summary>Has a window alone on the screen, large, or itself again, as a person does: the last from the menu bar or the Dock, where the window's buttons aren't in sight, else by
    /// the button that made it large.</summary>
    private async Task StandAsync(string title, string state)
    {
        const uint LeftDown = 1, LeftUp = 2;
        const ulong Option = 0x80000;
        nint window = Named(title);
        if (state == "Normal" && (Is(window, FullScreen) || Is(window, InDock)))
        {
            nint name = Written(Is(window, FullScreen) ? FullScreen : InDock);
            _ = AXUIElementSetAttributeValue(window, name, CFBooleanFalse);
            CFRelease(name);
            return;
        }
        (CGPoint corner, CGPoint size) = FrameOf(Green(window));
        (int x, int y) = ((int)(corner.X + (size.X / 2)), (int)(corner.Y + (size.Y / 2)));
        await MoveAsync(x, y);
        await Rest();
        foreach (uint kind in new[] { LeftDown, LeftUp })
        {
            Send(kind, x, y, state == "FullScreen" ? 0 : Option);
            await Rest();
        }
    }
}
