namespace Passenger.App.Welcome;

/// <summary>One entry of what the system lists of Passenger outside its windows (the taskbar's jump list, the Dock's
/// menu): its words, the tip the system shows beside them, and the arguments Passenger is started with when it is chosen, which a
/// running Passenger takes as a second start's.</summary>
public sealed record RecentShortcut(string Title, string Tip, IReadOnlyList<string> Arguments)
{
    /// <summary>The recent folders, solutions and projects, given newest first, each a start of Passenger naming its path
    /// alone, under the title every list has for it; those gone left out, as the system's lists have no mark for one.</summary>
    public static IEnumerable<(string Path, RecentShortcut Shortcut)> Recent(IEnumerable<RecentRow> newest) =>
        newest.Where(r => !r.Missing).Select(r => (r.Path, new RecentShortcut(r.Title.Shown, r.Path, [r.Path])));
}
