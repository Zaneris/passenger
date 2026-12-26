using Passenger.Core;

namespace Passenger.App;

/// <summary>What a page moved to another folder must not lose unseen: that it is open to anybody there, or protected where it
/// was not, or no longer builds, over the editors until the person hides it or the page has left that folder.</summary>
public partial class MainWindow
{
    private readonly List<(string Path, Words Why)> movedWarnings = [];

    /// <summary>What the banner warns of the pages moved, null while it says nothing.</summary>
    public string? MovedPagesSaid => MovedBanner.Said;

    private void AddMovedPages()
    {
        MovedBanner.Link(WindowWords.HideBanner, () =>
        {
            movedWarnings.Clear();
            ShowMovedPages();
        });
        // An Undo of the move takes its warning back with it.
        Editors.Commands.Ended += (_, _) => ShowMovedPages();
    }

    private void WarnOfMoved(IReadOnlyList<(string Path, Words Why)> warned)
    {
        movedWarnings.RemoveAll(w => warned.Any(n => PathNames.Same(n.Path, w.Path)));
        movedWarnings.AddRange(warned);
        ShowMovedPages();
        if (warned.Count > 0 && Mcp.AgentCall.Current is { } call)
        {
            // An agent moves files without looking at the window, so its answer carries the warning.
            string told = warned.Select(w => w.Why).Aggregate(Clauses.Below).English;
            call.ToldToo = call.ToldToo is { } before ? $"{before}\n{told}" : told;
        }
    }

    private void ShowMovedPages()
    {
        if (movedWarnings.Count == 0 && MovedBanner.Said is null)
        {
            return;
        }
        movedWarnings.RemoveAll(w => !File.Exists(w.Path));
        MovedBanner.Say(movedWarnings.Count == 0 ? null : movedWarnings.Select(w => w.Why).Aggregate(Clauses.Below));
    }
}
