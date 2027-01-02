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
    /// file shown in its place as the folder opened, with its text and caret then; and the look for it.</summary>
    private sealed record WaitingTab(KeptTab Kept, EditorGroup Group, IReadOnlySet<string> Before, bool Shown, Task<ShareFound> Look)
    {
        public (OpenDocument Document, int Version, Selection Caret)? Instead { get; set; }
    }

    private readonly List<WaitingTab> waitingTabs = [];

    /// <summary>The hold of each open file another machine's volume has on that volume (<see cref="RemoteVolume.Work"/>), wherever the open
    /// folder lies, so the window's thread waits for no host as it asks after the file.</summary>
    private readonly Dictionary<OpenDocument, IDisposable> volumes = new(ReferenceEqualityComparer.Instance);

    /// <summary>Holds the volume a file lies on now while it is <paramref name="open"/>, and no longer the one it lay on.</summary>
    private void FollowVolume(OpenDocument document, bool open = true)
    {
        volumes.Remove(document, out IDisposable? before);
        if (open && !document.OfNoFile && RemoteVolume.Of(document.Path) is { } volume)
        {
            volumes[document] = volume.Work();
        }
        before?.Dispose();
    }

    /// <summary>The look for each kept tab's file on a share, as the folder opens.</summary>
    private readonly Dictionary<KeptTab, Task<ShareFound>> looks = new(ReferenceEqualityComparer.Instance);

    /// <summary>How many times a folder's tabs were opened or let go of, so a host's late answer finds the ones it is of gone.</summary>
    private int tabsOpenings;

    /// <summary>A share whose host did not answer, or let nobody in, and how many tabs wait for it.</summary>
    public event Action<string, int>? ShareUnreached;

    /// <summary>Whether a tab waited for goes in a group, which stays in its split with none until then.</summary>
    private bool Awaited(EditorGroup group) => waitingTabs.Any(w => w.Group == group);

    /// <summary>The side of a split whose kept files are all waited for; null for any other.</summary>
    private EditorFrame.Leaf? AwaitedLeaf(EditorLayout kept)
    {
        if (kept.Split is not null || waitingTabs.LastOrDefault(w => kept.Tabs?.Any(t => ReferenceEquals(t, w.Kept)) == true) is not { } waits)
        {
            return null;
        }
        return new EditorFrame.Leaf(waits.Group);
    }

    /// <summary>Begins the look for each kept tab's file on a share, one that only the folder's .passenger names (its text says it
    /// is a share's) where it is the person's, each share's in turn and each share apart; and waits no longer than a person
    /// notices for those whose hosts are there, which then open in their places as any.</summary>
    private void LookAhead(IEnumerable<EditorLayout?> layouts, Func<string, bool> persons)
    {
        looks.Clear();
        List<KeptTab> tabs = [.. layouts.SelectMany(Kept).Where(t => FoundPaths.Askable(t.Path) ? ShareFiles.Is(t.Path) : persons(t.Path))];
        foreach (IGrouping<string, KeptTab> share in tabs.GroupBy(t => ShareFiles.ShareOf(t.Path), PathNames.Comparer))
        {
            Task<ShareFound>? before = null;
            foreach (KeptTab tab in share)
            {
                looks[tab] = before = LookAfterAsync(before, tab.Path);
            }
        }
        if (looks.Count > 0)
        {
            // The layout is made here and now, with the files there are.
            Synchronously.Run(() => Task.WhenAll(looks.Values).EndedWithin(RemoteVolume.AtOnce));
        }

        static IEnumerable<KeptTab> Kept(EditorLayout? layout) => layout is null ? [] : [.. layout.Tabs ?? [], .. Kept(layout.First), .. Kept(layout.Second)];
    }

    /// <summary>Looks for a file once the look before it on its share ended, asking a host of no more once it didn't answer.</summary>
    private static async Task<ShareFound> LookAfterAsync(Task<ShareFound>? before, string path)
    {
        if (before is not null && (await before.ConfigureAwait(false)).Answer == ShareAnswer.Unreached)
        {
            return new ShareFound(ShareAnswer.Unreached, path);
        }
        // Unheld: a host that is away keeps its thread for as long as the system tries it.
        return await BackgroundWork.UnheldThread(() => ShareFiles.Find(path)).ConfigureAwait(false);
    }

    /// <summary>The file found on a share, open already or opened with no tab from what was read of it; null where it could not be.</summary>
    private OpenDocument? Taken(ShareFound found)
    {
        if (found.Answer != ShareAnswer.There || found.Refused is not null || found.IsFolder)
        {
            return null;
        }
        if (Find(found.Path) is { } open)
        {
            return open;
        }
        if (found.Read is not { } ahead)
        {
            return Load(found.Path);
        }
        OpenDocument document = OpenDocument.Of(ahead, ParseOptions(ahead.Path));
        Arrive(document);
        return document;
    }

    /// <summary>Has each side of a split that still waits say so, once its host has had its moment.</summary>
    private async Task SayWaitingAsync(int opening)
    {
        await Task.Delay(Waits.Of(ShareFiles.Moment));
        if (opening == tabsOpenings)
        {
            foreach (WaitingTab waits in waitingTabs.Where(w => !w.Look.IsCompleted))
            {
                waits.Group.Say(EditorWords.WaitingForShare(ShareFiles.ShareOf(waits.Kept.Path)));
            }
        }
    }

    /// <summary>Forgets the tabs waited for, as the folder's go.</summary>
    private void ForgetWaiting()
    {
        tabsOpenings++;
        waitingTabs.Clear();
    }

    /// <summary>Takes each share's files as they are found, each share apart, so one that is away keeps no other's waiting.</summary>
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
        if (waitingTabs.Count > 0)
        {
            IdeErrors.Observe(SayWaitingAsync(tabsOpenings));
        }
    }

    /// <summary>Whether a tab waited for is opening now.</summary>
    private bool coming;

    /// <summary>A file opened by hand while its tab was waited for, which then waits no more.</summary>
    private void OpenedMeanwhile(OpenDocument document)
    {
        if (!coming && waitingTabs.RemoveAll(w => PathNames.Same(w.Kept.Path, document.Path)) > 0)
        {
            // Once its tab has its place, which may be in the split that waited for it.
            UiThread.Post(Collapse);
        }
    }

    private async Task LookForAsync(string share, IReadOnlyList<WaitingTab> tabs, int opening)
    {
        int unreached = 0;
        foreach (WaitingTab tab in tabs)
        {
            ShareFound found = await tab.Look;
            if (opening != tabsOpenings)
            {
                return;
            }
            if (!waitingTabs.Contains(tab))
            {
                continue;
            }
            if (found.Answer == ShareAnswer.Unreached || found.Answer == ShareAnswer.There && !Came(tab, found))
            {
                unreached++;
            }
            else
            {
                waitingTabs.Remove(tab);
                // One gone leaves its split with nothing to show.
                Collapse();
            }
        }
        if (unreached > 0)
        {
            foreach (WaitingTab tab in tabs.Where(waitingTabs.Contains))
            {
                tab.Group.Say(EditorWords.ShareAway(share));
            }
            ShareUnreached?.Invoke(share, unreached);
        }
    }

    /// <summary>Opens a tab whose host answered, shown only where the person has done nothing since in the file shown in its
    /// place; false where it could not be read after all.</summary>
    private bool Came(WaitingTab tab, ShareFound found)
    {
        bool untouched = Untouched(tab);
        EditorGroup group = GroupOf(tab);
        coming = true;
        OpenDocument? document = Taken(found);
        coming = false;
        if (document is null)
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
