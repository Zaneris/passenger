using Avalonia;
using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Welcome;

/// <summary>The menu of a recent folder, solution or project, one wherever a recent one is listed (the Welcome screen's
/// list, the toolbar's project widget): Open, Show in File Manager, greyed while it is gone from disk, Copy Path, then
/// Remove from Recent Solutions, which leaves its files as they are.</summary>
internal static class RecentMenu
{
    public static IReadOnlyList<Control> Of(RecentRow row, Visual from, Action open, Action reveal, Action remove) =>
    [
        ListMenus.Open(WelcomeWords.Open, open),
        ListMenus.Item(FileManager.Showing, reveal, row.Missing ? Refusals.RecentGone : null),
        ListMenus.Item(SharedWords.CopyPath, () => IdeErrors.Observe(ClipboardText.CopyAsync(from, row.Path))),
        new Separator(),
        ListMenus.Remove(WelcomeWords.RemoveFromRecent, remove),
    ];
}
