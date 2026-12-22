namespace Passenger.App;

/// <summary>How the main menu stands on the toolbar where the system has no menu bar of its own: behind its button, or as a
/// bar of its menus' titles, those the toolbar has no room for behind the button after them.</summary>
public enum MainMenuLook
{
    Button,
    MenuBar,
}

/// <summary>Where the toolbar's buttons stand: at the title bar's two ends, or in a row starting at the left, of its own under
/// the title bar, or in it where the system has the menus in a bar of its own (macOS) and leaves it the room.</summary>
public enum ToolbarPlace
{
    TitleBar,
    Row,
}

/// <summary>Where each editor group's tabs stand: a row across its top, or a column down its left or right side, which
/// fits more of them.</summary>
public enum EditorTabsPlace
{
    Top,
    Left,
    Right,
}

/// <summary>How tool windows are named and gone between, each a whole of its own: by their icons on the stripes alone, or,
/// no stripe standing, by titled tabs, a place's windows along its foot (the open one's joined to it) and a hidden one's
/// along the window's edge.</summary>
public enum ToolWindowLook
{
    StripeIcons,
    TitledTabs,
}

/// <summary>What closing a tool window does to its stripe icon or its tab: keeps it, or takes it away until the window is
/// opened again from the View menu, Find Action or its keys.</summary>
public enum ClosedToolWindows
{
    KeepIcons,
    LeaveStripe,
}

/// <summary>When the side tool windows run the window's whole height, the bottom ones between them: once the window is
/// wide for its height, and back once it is not, always, or never.</summary>
public enum WideLayout
{
    OnceWide,
    Always,
    Never,
}

/// <summary>Where Find in Files' results stay once a match is gone to: in its popup alone, closed with it, or kept in the
/// Find window as well, to go back to.</summary>
public enum FindResults
{
    Popup,
    FindWindow,
}
