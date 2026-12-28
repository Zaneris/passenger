namespace Passenger.App.Docking;

/// <summary>What becomes of what a tool window shows of a folder as the IDE's window leaves it, declared as each is made
/// (<see cref="ToolWindow.Leaves"/>): a window's view is made once and outlives the folder, and places it kept of the last one
/// would be gone to, or replaced in, from the next.</summary>
public sealed class ToolWindowLeaves
{
    private readonly Action? empty;

    private ToolWindowLeaves(Action? empty) => this.empty = empty;

    /// <summary>What it found or was given stays until it is emptied: done as the folder is left
    /// (<see cref="DockHost.LeaveFolder"/>), its view built or not.</summary>
    public static ToolWindowLeaves Emptied(Action empty) => new(empty);

    /// <summary>It lists what the window's session holds, and is bound to the next one's as the window is.</summary>
    public static ToolWindowLeaves WithSession { get; } = new(null);

    /// <summary>It shows the file or design in front, all of which close as the folder is left.</summary>
    public static ToolWindowLeaves WithFiles { get; } = new(null);

    internal void Leave() => empty?.Invoke();
}
