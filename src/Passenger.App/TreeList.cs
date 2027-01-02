using System.Collections.Specialized;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>How far Expand All opens a tree (<see cref="TreeList.ExpandAll"/>).</summary>
public enum TreeReach
{
    /// <summary>Every row, at every depth.</summary>
    Whole,

    /// <summary>The rows shown now, a level at each asking, where a tree has no end (an object's members) or grows a picture beside it.</summary>
    OneLevel,

    /// <summary>The rows whose own rows are read already, where reading them asks what only the person begins (a database connected to).</summary>
    WhatIsRead,
}

/// <summary>A list drawing a tree's rows (<see cref="ITreeRow"/>), the one list every tree window draws its rows in: a
/// screen reader meets it as a tree and each row as a tree item, saying its level, its place among the rows under the
/// same row ("3 of 12") and whether it is open or closed, changing as it opens or closes (<see cref="TreeRowPeer"/>).
/// Nothing is worked out until a reader first asks of a row, so a tree no reader reads costs nothing more to show.</summary>
public class TreeList : ListBox
{
    /// <summary>Each row's level and place, worked out as a reader first asks of one since the rows last changed.</summary>
    private (int Level, int Position, int Size)[]? places;

    /// <summary>Whether a reader has asked of a row, after which its rows' peers are told of what changes.</summary>
    private bool heard;

    /// <summary>Whether the rows' peers are to be told again, once the rows have settled.</summary>
    private bool telling;

    private Func<object, ITreeRow?> rowOf = item => item as ITreeRow;
    private Action<object>? toggle;

    public TreeList()
    {
        Items.CollectionChanged += (_, e) =>
        {
            places = null;
            Retell();
            StayOnRows(e);
        };
    }

    /// <summary>Where the view stood as rows came or went above it, a row's height then, and how far they moved those it shows;
    /// null once it followed them.</summary>
    private (double At, double Row, double By)? above;

    /// <summary>Rows come or gone above the view (a project's, read again while a person looks further down) leave it on the
    /// rows it shows, where Avalonia keeps how far it is scrolled and so shows others. A view at the top stays there.</summary>
    private void StayOnRows(NotifyCollectionChangedEventArgs change)
    {
        int come = change.Action == NotifyCollectionChangedAction.Add ? change.NewItems!.Count : 0;
        int gone = change.Action == NotifyCollectionChangedAction.Remove ? change.OldItems!.Count : 0;
        if (come + gone == 0 || Scroll is not { Offset.Y: > 0 } view)
        {
            above = null;
            return;
        }
        (double at, double row, double by) = above is { } moving && moving.At == view.Offset.Y ? moving
            : (view.Offset.Y, view.Extent.Height / Math.Max(1, ItemCount - come + gone), 0);
        double from = Math.Max(change.NewStartingIndex, change.OldStartingIndex) * row;
        double top = at + by;
        if (from < top)
        {
            by += come > 0 ? come * row : -Math.Min(gone * row, top - from);
        }
        if (above is null)
        {
            LayoutUpdated += FollowAbove;
        }
        above = (at, row, by);
    }

    /// <summary>The view moved with the rows it shows, once they are laid out where they now stand and nothing else moved it.</summary>
    private void FollowAbove(object? sender, EventArgs e)
    {
        LayoutUpdated -= FollowAbove;
        if (above is { } moved && Scroll is { } view && view.Offset.Y == moved.At)
        {
            view.Offset = view.Offset.WithY(moved.At + moved.By);
        }
        above = null;
    }

    protected override Type StyleKeyOverride => typeof(ListBox);

    /// <summary>Reads its items' rows by <paramref name="row"/> (an item that holds its row), and opens or closes one by
    /// <paramref name="opens"/>, as a reader's expand and collapse do; a list given none reads each item as its row and
    /// opens none.</summary>
    public void Rows<T>(Func<T, ITreeRow> row, Action<T>? opens)
        where T : class
    {
        rowOf = item => item is T each ? row(each) : null;
        toggle = opens is null ? null : item =>
        {
            if (item is T each)
            {
                opens(each);
            }
        };
        places = null;
    }

    /// <summary>How far <see cref="ExpandAll"/> goes: every row there is, unless what the tree shows has no end or is costly to read.</summary>
    public TreeReach Reach { get; set; }

    /// <summary>Whether <see cref="ExpandAll"/> is opening rows now, each of which leaves the choice where it is.</summary>
    public bool IsOpeningAll { get; private set; }

    /// <summary>Whether the tree has a row to open or close, which Expand All and Collapse All need.</summary>
    public bool Opens => toggle is not null && Items.Any(item => item is not null && rowOf(item)?.Expands == true);

    /// <summary>Opens the tree's closed rows as each one's chevron does, those that come under them too, as far as
    /// <see cref="Reach"/> says, the choice left where it is.</summary>
    public void ExpandAll()
    {
        object? chosen = SelectedItem;
        HashSet<object> asked = new(ReferenceEqualityComparer.Instance);
        object[] shown = [.. Items.OfType<object>()];
        IsOpeningAll = true;
        try
        {
            IEnumerable<object> rows = Reach == TreeReach.OneLevel ? shown : Down();
            foreach (object item in rows)
            {
                if (rowOf(item) is { Expands: true, IsExpanded: false } row && asked.Add(item) && (Reach != TreeReach.WhatIsRead || row.IsRead))
                {
                    toggle?.Invoke(item);
                }
            }
        }
        finally
        {
            IsOpeningAll = false;
        }
        SelectedItem = chosen;
        Retell();

        // The rows as they stand when each is come to, those just opened among them.
        IEnumerable<object> Down()
        {
            for (int at = 0; at < ItemCount; at++)
            {
                if (Items[at] is { } item)
                {
                    yield return item;
                }
            }
        }
    }

    /// <summary>Closes every row open, the deepest first; where the chosen row goes with those over it, the row left over it
    /// is chosen, with the keys where the tree had them.</summary>
    public void CollapseAll()
    {
        bool keys = IsKeyboardFocusWithin;
        List<object> over = [];
        for (int at = SelectedIndex, depth = int.MaxValue; at >= 0; at--)
        {
            if (Items[at] is { } item && rowOf(item) is { } row && row.Depth < depth)
            {
                depth = row.Depth;
                over.Add(item);
            }
        }
        for (int at = ItemCount - 1; at >= 0; at--)
        {
            if (at < ItemCount && Items[at] is { } item && rowOf(item) is { IsExpanded: true })
            {
                toggle?.Invoke(item);
            }
        }
        SelectedItem = over.FirstOrDefault(Items.Contains);
        if (keys)
        {
            ListKeys.Hold(this);
        }
        Retell();
    }

    /// <summary>Has the peers of the rows shown tell a reader again whether each is open, once the rows have settled: a row
    /// opened or closed with nothing under it changes no row.</summary>
    public void Retell()
    {
        if (!heard || telling)
        {
            return;
        }
        telling = true;
        UiThread.Post(() =>
        {
            telling = false;
            foreach (Control container in GetRealizedContainers())
            {
                (ControlAutomationPeer.FromElement(container) as TreeRowPeer)?.Tell();
            }
        });
    }

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new TreeRowItem();

    protected override void ContainerForItemPreparedOverride(Control container, object? item, int index)
    {
        base.ContainerForItemPreparedOverride(container, item, index);
        Retell();
    }

    protected override void ContainerIndexChangedOverride(Control container, int oldIndex, int newIndex)
    {
        base.ContainerIndexChangedOverride(container, oldIndex, newIndex);
        Retell();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TreeListPeer(this);

    /// <summary>The row a container shows, if it shows one.</summary>
    private ITreeRow? RowIn(Control container) => ItemFromContainer(container) is { } item ? rowOf(item) : null;

    /// <summary>How deep the row a container shows stands, and whether it is open, null for one with nothing under it; null for
    /// a container showing no row.</summary>
    internal (int Depth, bool? Open)? Told(Control container) =>
        RowIn(container) is { } row ? (row.Depth, row.Expands ? row.IsExpanded : null) : null;

    /// <summary>A container's row's level (from 1), its place among the rows under the row it sits under, and how many
    /// those are; null for a container showing nothing.</summary>
    private (int Level, int Position, int Size)? PlaceOf(Control container)
    {
        int index = IndexFromContainer(container);
        if (index < 0 || index >= ItemCount)
        {
            return null;
        }
        heard = true;
        places ??= Places();
        return places[index];
    }

    /// <summary>Every row's level and place, in one pass down the rows: a row starts a run of rows beside it at its depth
    /// where none is open there, and a row less deep ends the runs deeper than it.</summary>
    private (int Level, int Position, int Size)[] Places()
    {
        int count = ItemCount;
        int[] depths = new int[count];
        int least = int.MaxValue;
        for (int at = 0; at < count; at++)
        {
            depths[at] = Items[at] is { } item && rowOf(item) is { } row ? row.Depth : 0;
            least = Math.Min(least, depths[at]);
        }
        int[] runOf = new int[count];
        int[] positions = new int[count];
        List<int> sizes = [];
        List<int> open = [];
        for (int at = 0; at < count; at++)
        {
            int level = depths[at] - least;
            if (open.Count > level + 1)
            {
                open.RemoveRange(level + 1, open.Count - level - 1);
            }
            while (open.Count < level + 1)
            {
                open.Add(-1);
            }
            if (open[level] < 0)
            {
                open[level] = sizes.Count;
                sizes.Add(0);
            }
            runOf[at] = open[level];
            positions[at] = ++sizes[open[level]];
        }
        (int Level, int Position, int Size)[] made = new (int, int, int)[count];
        for (int at = 0; at < count; at++)
        {
            made[at] = (depths[at] - least + 1, positions[at], sizes[runOf[at]]);
        }
        return made;
    }

    /// <summary>A tree's row as the list holds it, met by a reader through its <see cref="TreeRowPeer"/>.</summary>
    private sealed class TreeRowItem : ListBoxItem
    {
        protected override Type StyleKeyOverride => typeof(ListBoxItem);

        protected override AutomationPeer OnCreateAutomationPeer() => new TreeRowPeer(this);
    }

    private sealed class TreeListPeer(TreeList owner) : ListBoxAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tree;
    }

    /// <summary>A tree's row as a reader meets it: a tree item, open or closed where it has rows under it (a row with none
    /// says neither), its level and place given to the system as <see cref="AutomationProperties.PositionInSetProperty"/> and
    /// <see cref="AutomationProperties.SizeOfSetProperty"/>. Avalonia's bridges pass a place on only to Linux's AT-SPI and
    /// Windows' UI Automation, and a level to none, so its name, the words it shows, says the level, and the place where the
    /// system is not told it.</summary>
    public sealed class TreeRowPeer : RowPeer, IExpandCollapseProvider
    {
        /// <summary>Whether the system is told a row's place by its own bridge, which reads the properties set here.</summary>
        private static readonly bool PlaceToldApart = OperatingSystem.IsLinux() || OperatingSystem.IsWindows();

        /// <summary>Whether the row was open, closed or neither when a reader was last told.</summary>
        private ExpandCollapseState told;

        internal TreeRowPeer(ListBoxItem owner)
            : base(owner)
        {
            told = ExpandCollapseState;
            Place();
        }

        private TreeList? List => ItemsControlFromItemContainer(Owner) as TreeList;

        private ITreeRow? Row => List?.RowIn(Owner);

        /// <summary>Its level, from 1 for the rows nothing is over; 0 while it shows no row.</summary>
        public int Level => List?.PlaceOf(Owner)?.Level ?? 0;

        /// <summary>Its place among the rows under the row it sits under, from 1.</summary>
        public int PositionInSet => List?.PlaceOf(Owner)?.Position ?? 0;

        /// <summary>How many rows sit under the row it sits under, itself among them.</summary>
        public int SizeOfSet => List?.PlaceOf(Owner)?.Size ?? 0;

        public ExpandCollapseState ExpandCollapseState => Row switch
        {
            { Expands: true, IsExpanded: true } => ExpandCollapseState.Expanded,
            { Expands: true } => ExpandCollapseState.Collapsed,
            _ => ExpandCollapseState.LeafNode,
        };

        public bool ShowsMenu => false;

        public void Expand() => Open(ExpandCollapseState.Collapsed);

        public void Collapse() => Open(ExpandCollapseState.Expanded);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.TreeItem;

        /// <summary>Its place and level for macOS' outline, which Avalonia's bridge has no other word for.</summary>
        protected override string? GetAutomationIdCore() => base.GetAutomationIdCore() ?? (OperatingSystem.IsMacOS() ? MacRows.IdOf(List?.IndexFromContainer(Owner) ?? 0, Level) : null);

        protected override string? GetNameCore()
        {
            string? words = base.GetNameCore();
            if (List?.PlaceOf(Owner) is not { } place)
            {
                return words;
            }
            Words said = PlaceSaid(place.Level, place.Position, place.Size);
            return (string.IsNullOrWhiteSpace(words) ? said : SharedWords.TreeRowNamed(row: Words.Verbatim(words), place: said)).Shown;
        }

        /// <summary>What a reader hears of a row's place after its words: its level, and where the system is not told the
        /// row's place by its own bridge, which it is of the rows beside it and how many those are.</summary>
        private static Words PlaceSaid(int level, int position, int size)
        {
            Words deep = Numbers.Words(level);
            return PlaceToldApart ? SharedWords.TreeRowLevel(level: deep) : SharedWords.TreeRowPlace(level: deep, position: Numbers.Words(position), size: Numbers.Words(size));
        }

        /// <summary>A row with nothing under it is no row that opens, so a reader says neither open nor closed of it.</summary>
        protected override object? GetProviderCore(Type providerType) =>
            providerType == typeof(IExpandCollapseProvider) && ExpandCollapseState == ExpandCollapseState.LeafNode ? null : base.GetProviderCore(providerType);

        /// <summary>Tells a reader whether the row is open now, where that changed, and gives the system its place again: a
        /// row come to have nothing under it, as its container now shows a row with none, gives no open state to tell.</summary>
        internal void Tell()
        {
            Place();
            ExpandCollapseState now = ExpandCollapseState;
            if (now != told)
            {
                ExpandCollapseState was = told;
                told = now;
                PeerChanges.Tell(this, ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, was, now);
            }
        }

        private void Place()
        {
            (int Level, int Position, int Size)? place = List?.PlaceOf(Owner);
            AutomationProperties.SetPositionInSet(Owner, place?.Position ?? -1);
            AutomationProperties.SetSizeOfSet(Owner, place?.Size ?? -1);
        }

        /// <summary>Opens or closes the row as its tree's keys do, where it stands as <paramref name="from"/> in a tree that
        /// opens and closes its rows.</summary>
        private void Open(ExpandCollapseState from)
        {
            EnsureEnabled();
            if (ExpandCollapseState == from && List is { toggle: { } opens } list && list.ItemFromContainer(Owner) is { } item)
            {
                opens(item);
                list.Retell();
            }
        }
    }
}
