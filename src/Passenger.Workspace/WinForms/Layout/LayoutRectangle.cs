namespace Passenger.Workspace.WinForms.Layout;

/// <summary>A place and a size in a holder's client area, as Windows Forms keeps a control's bounds and its layout works them
/// out.</summary>
public readonly record struct LayoutRectangle(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    /// <summary>Whether it is no rectangle at all: at the origin and of no size.</summary>
    public bool IsEmpty => this == default;
}
