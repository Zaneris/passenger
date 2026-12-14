using Avalonia;
using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Welcome;

/// <summary>A recent solution's menu, one wherever recent solutions are listed (the Welcome screen's list, the project
/// widget's): Open, Show in File Manager (greyed for one gone from disk), Copy Path, and Remove from Recent Solutions,
/// which forgets it and leaves its files as they are.</summary>
public static class RecentMenus
{
    /// <summary>The items for <paramref name="row"/>, each doing what its list does; <paramref name="from"/> finds the
    /// clipboard.</summary>
    public static IReadOnlyList<Control> Of(RecentRow row, Visual from, Action open, Action reveal, Action remove) =>
    [
        ListMenus.Open(WelcomeWords.Open, open),
        ListMenus.Item(FileManager.Showing, reveal, row.Missing ? Refusals.RecentGone : null),
        ListMenus.Item(SharedWords.CopyPath, () => IdeErrors.Observe(ClipboardText.CopyAsync(from, row.Path))),
        new Separator(),
        ListMenus.Remove(WelcomeWords.RemoveFromRecent, remove),
    ];
}
