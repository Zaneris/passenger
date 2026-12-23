using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Editors;

/// <summary>The tabs a folder kept of the person's files on a share: each comes once its host answered, in its place among
/// the others, the window working meanwhile; one whose host is away stays kept, for the next time the folder opens.</summary>
public sealed partial class EditorArea
{
    /// <summary>A tab waited for: the group it was in, the files kept before it there, and, where it was the one shown, the
    /// file shown in its place as the folder opened, with its text and caret then.</summary>
    private sealed record WaitingTab(KeptTab Kept, EditorGroup Group, IReadOnlySet<string> Before, bool Shown)
    {
        public (OpenDocument Document, int Version, Selection Caret)? Instead { get; set; }
    }

    private readonly List<WaitingTab> waitingTabs = [];

    /// <summary>How many times a folder's tabs were opened or let go of, so a host's late answer finds the ones it is of gone.</summary>
    private int tabsOpenings;

    /// <summary>A share whose host did not answer, or let nobody in, and how many tabs wait for it.</summary>
    public event Action<string, int>? ShareUnreached;

    /// <summary>Forgets the tabs waited for, as the folder's go.</summary>
    private void ForgetWaiting()
    {
        tabsOpenings++;
        waitingTabs.Clear();
    }

    /// <summary>Asks each share for its files, each share apart, so one that is away keeps no other's waiting.</summary>
    private void LookForWaiting()
    {
        foreach (WaitingTab waits in waitingTabs)
        {
            waits.Instead = GroupOf(waits).Active is { OfNoFile: false } shown ? (shown, shown.Text.Version, GroupOf(waits).SelectionsOf(shown).Primary) : null;
        }
        foreach (IGrouping<string, WaitingTab> share in waitingTabs.GroupBy(w => ShareFiles.ShareOf(w.Kept.Path), PathNames.Comparer).ToList())
        {
            IdeErrors.Observe(LookForAsync(share.Key, [.. share], tabsOpenings));
        }
    }

    /// <summary>Whether a tab waited for is opening now.</summary>
    private bool coming;

    /// <summary>A file opened by hand while its tab was waited for, which then waits no more.</summary>
    private void OpenedMeanwhile(OpenDocument document)
    {
        if (!coming)
        {
            waitingTabs.RemoveAll(w => PathNames.Same(w.Kept.Path, document.Path));
        }
    }

    private async Task LookForAsync(string share, IReadOnlyList<WaitingTab> tabs, int opening)
    {
        int unreached = 0;
        foreach (WaitingTab tab in tabs)
        {
            // Unheld: a host that is away keeps its thread for as long as the system tries it. Asked of no more once it didn't answer.
            ShareAnswer answer = unreached > 0 ? ShareAnswer.Unreached : await BackgroundWork.UnheldThread(() => ShareFiles.Look(tab.Kept.Path));
            if (opening != tabsOpenings)
            {
                return;
            }
            if (!waitingTabs.Contains(tab))
            {
                continue;
            }
            if (answer == ShareAnswer.Unreached || answer == ShareAnswer.There && !Came(tab))
            {
                unreached++;
            }
            else
            {
                waitingTabs.Remove(tab);
            }
        }
        if (unreached > 0)
        {
            ShareUnreached?.Invoke(share, unreached);
        }
    }

    /// <summary>Opens a tab whose host answered, shown only where the person has done nothing since in the file shown in its
    /// place; false where it could not be read after all.</summary>
    private bool Came(WaitingTab tab)
    {
        bool untouched = Untouched(tab);
        EditorGroup group = GroupOf(tab);
        coming = true;
        OpenDocument? read = Load(tab.Kept.Path);
        coming = false;
        if (read is not { } document)
        {
            return false;
        }
        group.Add(document, PlaceOf(tab, [.. group.Tabs.Select(t => t.Document.Path)]), tab.Kept.Pinned);
        TextPosition at = new(Math.Clamp(tab.Kept.Line, 0, document.Text.Snapshot.LineCount - 1), Math.Max(0, tab.Kept.Column));
        group.Remember(document, SelectionSet.Single(document.Text.Snapshot.GetOffset(at)));
        if (untouched)
        {
            group.Show(document);
            group.Editor.GoTo(at);
            Refresh();
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
        return true;
    }

    /// <summary>The group a tab goes in: its own while it is there, else the main window's current one.</summary>
    private EditorGroup GroupOf(WaitingTab tab) => FrameOf(tab.Group) is null ? main.Current : tab.Group;

    /// <summary>Whether a tab was the one shown, and the file shown in its place stands as it was then.</summary>
    private bool Untouched(WaitingTab tab) => tab.Shown && (GroupOf(tab).Active, tab.Instead) switch
    {
        (null, null) => true,
        ({ } now, { } then) => now == then.Document && now.Text.Version == then.Version && GroupOf(tab).SelectionsOf(now).Primary == then.Caret,
        _ => false,
    };

    /// <summary>Where a tab goes among files: after the last of those kept before it.</summary>
    private static int PlaceOf(WaitingTab tab, IReadOnlyList<string> files)
    {
        int place = files.Count;
        while (place > 0 && !tab.Before.Contains(files[place - 1]))
        {
            place--;
        }
        return place;
    }

    /// <summary>A group's tabs as kept, those it waits for among them, and the place of the one shown.</summary>
    private (List<KeptTab> Tabs, int Shown) WithWaiting(EditorGroup group, List<KeptTab> tabs, int shown)
    {
        foreach (WaitingTab waits in waitingTabs.Where(w => GroupOf(w) == group))
        {
            int place = PlaceOf(waits, [.. tabs.Select(t => t.Path)]);
            tabs.Insert(place, waits.Kept);
            shown = Untouched(waits) ? place : shown >= place ? shown + 1 : shown;
        }
        return (tabs, shown);
    }
}
