// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Layout/CommonProperties.cs (the dock and anchor section, GetSpecifiedBounds,
// UpdateSpecifiedBounds, the auto-size section), src/System.Windows.Forms/System/Windows/Forms/Layout/AnchorStyles.cs,
// src/System.Windows.Forms/System/Windows/Forms/Layout/DockStyle.cs, src/System.Windows.Forms/System/Windows/Forms/Layout/AutoSizeMode.cs
// and src/System.Windows.Forms/System/Windows/Forms/BoundsSpecified.cs.
namespace Passenger.Workspace.WinForms.Layout;

[Flags]
public enum AnchorStyles
{
    None = 0,
    Top = 1,
    Bottom = 2,
    Left = 4,
    Right = 8,
}

public enum DockStyle
{
    None,
    Top,
    Bottom,
    Left,
    Right,
    Fill,
}

/// <summary>Which of a control's bounds its code gave it, rather than its layout.</summary>
[Flags]
public enum BoundsSpecified
{
    None = 0,
    X = 1,
    Y = 2,
    Width = 4,
    Height = 8,
    Location = X | Y,
    Size = Width | Height,
    All = Location | Size,
}

/// <summary>How an AutoSize control keeps to the size it wants.</summary>
public enum AutoSizeMode
{
    GrowAndShrink,
    GrowOnly,
}

/// <summary>What a control's holder lays it out by, as Windows Forms keeps it with the control: its Dock or its Anchor (the
/// two exclusive, a dock none unless set, an anchor top and left), the bounds its code last specified, which its layout
/// changing it leaves, whether it is AutoSize and how it keeps to the size it wants.</summary>
internal sealed class LayoutProperties
{
    public const AnchorStyles DefaultAnchor = AnchorStyles.Top | AnchorStyles.Left;

    private AnchorStyles anchor = DefaultAnchor;
    private DockStyle dock = DockStyle.None;
    private LayoutRectangle? specified;

    public DockStyle Dock => dock;

    /// <summary>Its anchors, the default while it is docked.</summary>
    public AnchorStyles Anchor => dock == DockStyle.None ? anchor : DefaultAnchor;

    /// <summary>Whether its holder's default layout places it by its anchors: anchored otherwise than top and left and not
    /// docked.</summary>
    public bool NeedsAnchorLayout => dock == DockStyle.None && anchor != DefaultAnchor;

    public bool NeedsDockLayout => dock != DockStyle.None;

    /// <summary>Whether its holder sizes it to the size it wants where it is AutoSize and anchored (<see cref="LayoutControl.Preferred"/>).</summary>
    public AutoSizeMode? AutoSize { get; init; }

    public bool AutoSizedAndAnchored => AutoSize is not null && dock == DockStyle.None;

    /// <summary>Its Anchor set, which takes its dock away.</summary>
    public void SetAnchor(AnchorStyles value)
    {
        anchor = value;
        dock = DockStyle.None;
    }

    /// <summary>Its Dock set, which takes the anchor it had with it.</summary>
    public void SetDock(DockStyle value)
    {
        dock = value;
        anchor = DefaultAnchor;
    }

    /// <summary>The bounds its code last specified; the control's own where nothing but its code changed them.</summary>
    public LayoutRectangle SpecifiedBounds(LayoutRectangle current) => specified ?? current;

    /// <summary>What a change of bounds leaves specified: the parts given by code as given, the parts changed by its layout
    /// as they were before, kept apart once the two differ.</summary>
    public void UpdateSpecifiedBounds(LayoutRectangle current, LayoutRectangle changed, BoundsSpecified given)
    {
        LayoutRectangle original = SpecifiedBounds(current);
        bool xKept = (given & BoundsSpecified.X) == 0 && changed.X != original.X;
        bool yKept = (given & BoundsSpecified.Y) == 0 && changed.Y != original.Y;
        bool widthKept = (given & BoundsSpecified.Width) == 0 && changed.Width != original.Width;
        bool heightKept = (given & BoundsSpecified.Height) == 0 && changed.Height != original.Height;
        specified = xKept || yKept || widthKept || heightKept
            ? new LayoutRectangle(xKept ? original.X : changed.X, yKept ? original.Y : changed.Y, widthKept ? original.Width : changed.Width, heightKept ? original.Height : changed.Height)
            : null;
    }
}
