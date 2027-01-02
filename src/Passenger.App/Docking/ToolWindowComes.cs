namespace Passenger.App.Docking;

/// <summary>What brings a tool window to its stripe in the default layout, declared as each is made
/// (<see cref="ToolWindow.Comes"/>): it stands there from the first, or it waits off it for its first use, once shown however
/// it is (its action, More Tool Windows) or as what it is for begins (<see cref="DockHost.Used"/>). Come, it stays until the
/// person closes it, and closed by them only they bring it back. One may stand by itself too while something holds
/// (<see cref="Holds"/>), which no layout keeps, and goes by itself after.</summary>
public sealed class ToolWindowComes
{
    private ToolWindowComes(bool waits, FolderHolds holds = FolderHolds.None, bool ofFolder = false)
    {
        Waits = waits;
        Holds = holds;
        OfFolder = ofFolder;
    }

    /// <summary>Whether it is off its stripe in the default layout until its first use.</summary>
    public bool Waits { get; }

    /// <summary>What it stands on its stripe for while it lasts, before any use of it; none for one that waits for its use
    /// alone.</summary>
    public FolderHolds Holds { get; }

    /// <summary>Whether what it stands for is the folder's own: opened there it is that folder's still, and the next folder has
    /// it waiting; else one the person opens or moves meanwhile has come, and stays.</summary>
    public bool OfFolder { get; }

    /// <summary>There from the first: what people use all day, and what serves one kind of project
    /// (<see cref="ToolWindowServes"/>), there while the folder holds one.</summary>
    public static ToolWindowComes AtFirst { get; } = new(waits: false);

    /// <summary>Once it is shown, by its actions or what they find.</summary>
    public static ToolWindowComes WhenShown { get; } = new(waits: true);

    /// <summary>While a program is debugged.</summary>
    public static ToolWindowComes WithDebugging { get; } = new(waits: true, FolderHolds.Debugging);

    /// <summary>In a folder with a compose file or a Dockerfile, and in any other as Passenger first runs a container.</summary>
    public static ToolWindowComes WithContainers { get; } = new(waits: true, FolderHolds.ContainerFiles, ofFolder: true);

    /// <summary>In a folder with a bookmark, from its first.</summary>
    public static ToolWindowComes WithBookmarks { get; } = new(waits: true, FolderHolds.Bookmarks, ofFolder: true);
}
