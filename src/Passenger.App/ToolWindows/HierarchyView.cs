using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>A symbol in a hierarchy, and where going to it lands: a caller at its call, anything else at its name. The
/// place goes with its file's text while that is open, and with the file as it moves.</summary>
public sealed class HierarchyNode(HierarchyItem item, string path, TextPosition where)
{
    private readonly AnchoredLine place = new(where.Line, where.Column);

    public HierarchyItem Item { get; } = item;

    public string Path { get; private set; } = path;

    public TextPosition Where => new(place.Line, place.Column ?? 0);

    /// <summary>The symbol it names, where that is declared (a caller, where <see cref="Where"/> is its call); null for a place a
    /// value passes through.</summary>
    public ListedSymbol? Symbol { get; init; }

    /// <summary>The symbol's name as the window shows it (<see cref="HierarchyNames.Of"/>).</summary>
    public Words Name => HierarchyNames.Of(Item);

    /// <summary>A file opened: the places of the node's in it go with its text from now on.</summary>
    public void Attach(string file, TextDocument text)
    {
        if (PathNames.Same(Path, file))
        {
            place.Attach(text);
        }
        if (Symbol is { } symbol && PathNames.Same(symbol.Path, file))
        {
            symbol.Attach(text);
        }
    }

    /// <summary>A file closed (every one for none): the places of the node's in it stay where they were last
    /// read.</summary>
    public void Detach(string? file = null)
    {
        if (file is null || PathNames.Same(Path, file))
        {
            place.Follow();
            place.Detach();
        }
        if (Symbol is { } symbol && (file is null || PathNames.Same(symbol.Path, file)))
        {
            symbol.Detach();
        }
    }

    /// <summary>An open file was edited: whether the node's place moved with it.</summary>
    public bool Follow() => place.Follow();

    /// <summary>A file or folder moved, the node's own with it: whether it was among them.</summary>
    public bool Move(string from, string to)
    {
        Symbol?.Move(from, to);
        string moved = PathNames.Moved(Path, from, to);
        if (moved == Path)
        {
            return false;
        }
        Path = moved;
        return true;
    }
}

/// <summary>A hierarchy's symbol named for the window and an agent alike: a program's top-level statements by their class,
/// as the debugger names their frames ("Program (top-level statements)"), where the server gives the compiler's name for
/// the method it makes of them; any other as the server names it.</summary>
public static class HierarchyNames
{
    /// <summary>The name the server gives the method made of a program's top-level statements, after its class.</summary>
    private const string TopLevel = "<top-level-statements-entry-point>";

    public static Words Of(HierarchyItem item) => item.Name.IndexOf("." + TopLevel, StringComparison.Ordinal) is int at and > 0
        ? CompilerNames.TopLevelStatements(item.Name[..at])
        : Words.Verbatim(item.Name);
}

/// <summary>The one order a symbol's callers are listed in, the Hierarchy window's and an agent's alike: by file, then line,
/// then column, as usages lists its places, where the language server gives them in an order of its own, another at each
/// ask.</summary>
public static class CallerOrder
{
    /// <summary>The callers in order, each by the file its call is in (its path whole) and the call's line and column.</summary>
    public static IReadOnlyList<T> Of<T>(IEnumerable<T> callers, Func<T, string> path, Func<T, int> line, Func<T, int> column) =>
        [.. callers.OrderBy(path, StringComparer.Ordinal).ThenBy(line).ThenBy(column)];
}

/// <summary>One of a hierarchy's two directions: its toggle's label and how a node's next level is found.</summary>
public sealed record HierarchyDirection(Words Label, Func<HierarchyItem, Task<IReadOnlyList<HierarchyNode>>> Load)
{
    /// <summary>What its levels go without (a project that may add to them did not load), said over the tree; null for none.</summary>
    public Words? Without { get; init; }
}

/// <summary>A row of the tree: a node at its depth, open or not, its next level found the first time it opens.</summary>
public sealed class HierarchyRow(HierarchyNode node, int depth) : Observable, ITreeRow
{
    private bool expanded;
    private List<HierarchyRow>? below;

    public HierarchyNode Node { get; } = node;
    public int Depth { get; } = depth;

    /// <summary>The next level, once asked for; empty for a leaf.</summary>
    public IReadOnlyList<HierarchyNode>? Children
    {
        get => children;
        internal set
        {
            if (Set(ref children, value))
            {
                Raise(nameof(Expands));
            }
        }
    }

    private IReadOnlyList<HierarchyNode>? children;

    /// <summary>The next level's rows, made the first time it opens.</summary>
    internal IReadOnlyList<HierarchyRow>? Below => Children is null ? null : below ??= [.. Children.Select(c => new HierarchyRow(c, Depth + 1))];

    /// <summary>Whether it may open: a level not yet asked for may have rows.</summary>
    public bool Expands => Children is not { Count: 0 };

    public bool IsExpanded
    {
        get => expanded;
        internal set => Set(ref expanded, value);
    }

    /// <summary>Its node's place moved with an edit or its file: the row says where it is now.</summary>
    internal void Moved() => Raise(nameof(Node));

    /// <summary>Its opening while its next level is on its way, which another open waits for rather than opening it again.</summary>
    internal Task? Opening { get; set; }
}

/// <summary>The Hierarchy window, for calls (Ctrl+Alt+H), types (Ctrl+E, H) and a value's flow (Inspect This): the symbol
/// at the top, and under it a tree going one way, callers or callees, supertypes or subtypes, where its value comes from or
/// where it goes, each level asked of the language server as it is opened. The toggles switch the direction; Enter, F4, a double-click or a row's menu goes to a row, Right and Left
/// open and close (<see cref="TreeKeys"/>).</summary>
public sealed class HierarchyView : DockPanel
{
    /// <summary>How many levels below the top Expand All opens.</summary>
    private const int ExpandAllDepth = 5;

    /// <summary>The id the window's work of opening every row is told under.</summary>
    public const string Opening = "hierarchy.openAll";

    /// <summary>Counts what ends an <see cref="ExpandAllAsync"/> under way: another, Collapse All, another tree.</summary>
    private int expansions;

    private readonly TreeRows<HierarchyRow> rows = [];
    private readonly TreeList list;
    private readonly TextBlock title;
    /// <summary>The two directions, the first's key true.</summary>
    private readonly Segments<bool> ways = new() { Margin = new Thickness(Gaps.Normal, 0) };
    private readonly EmptyState placeholder;

    /// <summary>The symbol's name and the toggles, shown only once there is a hierarchy: an empty bar says nothing.</summary>
    private readonly Border bar;

    /// <summary>What the direction shown goes without, over the tree (<see cref="HierarchyDirection.Without"/>).</summary>
    private readonly TextBlock summary = MutedText.Summary();

    private (HierarchyDirection First, HierarchyDirection Second)? directions;
    private HierarchyNode? root;

    public HierarchyView()
    {
        title = new TextBlock { Classes = { StyleClasses.PaneTitle }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        ways.Add(true, Words.Verbatim(string.Empty));
        ways.Add(false, Words.Verbatim(string.Empty));
        ways.Chosen += (_, first) => IdeErrors.Observe(ChooseAsync(first));
        DockPanel top = new();
        DockPanel.SetDock(ways, Dock.Right);
        top.Children.Add(ways);
        top.Children.Add(title);
        bar = ToolBars.Top(top);
        bar.IsVisible = false;
        Children.Add(bar);
        Children.Add(summary);
        list = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = rows,
        };
        ReusedRows.Use(list, Row);
        rows.CollectionChanged += (_, _) => NameAgain();
        TreeKeys.Attach<HierarchyRow>(list, Toggle, row =>
        {
            GoToRequested?.Invoke(this, row.Node);
            return true;
        }, new ListActs { Files = row => (row as HierarchyRow)?.Node.Path, Copied = row => (row as HierarchyRow)?.Node.Name.Shown, CopyTitle = SharedWords.CopyName });
        ListMenus.Attach(list, () => list.SelectedItem is not HierarchyRow chosen ? [] :
        [
            ListMenus.Source(() => GoToRequested?.Invoke(this, chosen.Node)),
        ]);
        placeholder = new EmptyState(ToolWindowWords.HierarchyShownHere);
        placeholder.Offer([(AppActions.CallHierarchy, ActionTitles.CallHierarchy), (AppActions.TypeHierarchy, ActionTitles.TypeHierarchy),
            (AppActions.InspectThis, ActionTitles.InspectThis)]);
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        Children.Add(new Panel { Children = { list, placeholder } });
    }

    /// <summary>A row to go to.</summary>
    public event EventHandler<HierarchyNode>? GoToRequested;

    /// <summary>An action its empty state's links ask the window for.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>A level could not be listed, and why, for the status bar.</summary>
    public event EventHandler<Words>? Failed;

    public IReadOnlyList<HierarchyRow> Rows => rows;

    /// <summary>The heading over the tree, in the language in force.</summary>
    public string Title => title.Text ?? string.Empty;

    /// <summary>Which direction the tree goes: the first toggle's or the second's.</summary>
    public bool IsFirst => ways.Choice;

    /// <summary>What it says over the tree, in the language in force; null while it says nothing.</summary>
    public string? Summary => summary.IsVisible ? summary.Text : null;

    /// <summary>Shows a symbol's hierarchy, the first direction (or with <paramref name="first"/> false the second) open from the top.</summary>
    public Task ShowAsync(Words heading, HierarchyNode top, HierarchyDirection one, HierarchyDirection other, bool first = true)
    {
        ShownWords.Set(title, TextBlock.TextProperty, heading);
        // Narrowed beside the toggles it ends in an ellipsis; the whole heading is its tip.
        ShownWords.Set(title, ToolTip.TipProperty, heading);
        Unplace();
        root = top;
        directions = (one, other);
        ShownWords.Set(ways[true], ContentControl.ContentProperty, one.Label);
        ShownWords.Set(ways[false], ContentControl.ContentProperty, other.Label);
        bar.IsVisible = true;
        placeholder.IsVisible = false;
        return ChooseAsync(first);
    }

    /// <summary>The symbol Rename and its kin act on: the chosen row's own, else the one the hierarchy was asked for; null with
    /// none shown.</summary>
    public ListedSymbol? Symbol => (list.SelectedItem as HierarchyRow)?.Node.Symbol ?? root?.Symbol;

    /// <summary>The symbol the hierarchy was asked for; null with none shown.</summary>
    public ListedSymbol? Asked => root?.Symbol;

    /// <summary>Every symbol its rows name, in levels closed too.</summary>
    public IReadOnlyList<ListedSymbol> Symbols => rows.FirstOrDefault() is { } top ? [.. Every([top]).Select(r => r.Node.Symbol).OfType<ListedSymbol>()] : [];

    /// <summary>The rows with a place in each file, in levels closed too (a caller's call and its own declaration may be in two),
    /// so an edit asks only its own file's.</summary>
    private readonly Dictionary<string, HashSet<HierarchyRow>> placed = new(PathNames.Comparer);

    private void Place(HierarchyRow row)
    {
        foreach (string? path in (ReadOnlySpan<string?>)[row.Node.Path, row.Node.Symbol?.Path])
        {
            if (path is null)
            {
                continue;
            }
            if (!placed.TryGetValue(path, out HashSet<HierarchyRow>? there))
            {
                placed[path] = there = [];
            }
            there.Add(row);
        }
    }

    /// <summary>A file opened: the places its rows show in it go with its text from now on.</summary>
    public void Attach(string path, TextDocument text)
    {
        foreach (HierarchyRow row in placed.GetValueOrDefault(path) ?? [])
        {
            row.Node.Attach(path, text);
        }
    }

    /// <summary>A file closed: the places in it stay where they were last read.</summary>
    public void Detach(string path)
    {
        foreach (HierarchyRow row in placed.GetValueOrDefault(path) ?? [])
        {
            row.Node.Detach(path);
        }
    }

    /// <summary>An open file was edited: each row whose place moved with it says where it is now.</summary>
    public void Follow(string path)
    {
        if (!placed.TryGetValue(path, out HashSet<HierarchyRow>? there))
        {
            return;
        }
        foreach (HierarchyRow row in there)
        {
            if (PathNames.Same(row.Node.Path, path) && row.Node.Follow())
            {
                row.Moved();
            }
        }
    }

    /// <summary>A file or folder moved: each row of a file among them says where it is now.</summary>
    public void Move(string from, string to)
    {
        List<string> gone = [.. placed.Keys.Where(p => PathNames.Within(p, from))];
        HashSet<HierarchyRow> among = [.. gone.SelectMany(p => placed[p])];
        gone.ForEach(p => placed.Remove(p));
        foreach (HierarchyRow row in among)
        {
            if (row.Node.Move(from, to))
            {
                row.Moved();
            }
            Place(row);
        }
    }

    private static IEnumerable<HierarchyRow> Every(IEnumerable<HierarchyRow> level) => level.SelectMany(row => Every(row.Below ?? []).Prepend(row));

    /// <summary>Shows the same hierarchy as asked again after a rename: the rows open then open again and the same one chosen,
    /// each told by its place, as a rename moves no line.</summary>
    public async Task ShowAgainAsync(Words heading, HierarchyNode top, HierarchyDirection one, HierarchyDirection other)
    {
        HashSet<(int, string, int)> opened = [.. rows.Where(r => r.IsExpanded).Select(PlaceOf)];
        (int, string, int)? chosen = list.SelectedItem is HierarchyRow was ? PlaceOf(was) : null;
        IReadOnlyList<ListedSymbol> before = Symbols;
        await ShowAsync(heading, top, one, other, IsFirst);
        for (int at = 0; at < rows.Count && root == top; at++)
        {
            if (!rows[at].IsExpanded && rows[at].Expands && opened.Contains(PlaceOf(rows[at])))
            {
                await ExpandAsync(rows[at]);
            }
        }
        if (root != top)
        {
            return;
        }
        foreach (ListedSymbol now in Symbols)
        {
            foreach (ListedSymbol same in before.Where(b => b.WasRenamed && b.At == now.At && PathNames.Same(b.Path, now.Path)))
            {
                now.TakeNames(same);
            }
        }
        list.SelectedItem = rows.FirstOrDefault(r => PlaceOf(r) == chosen) ?? rows.FirstOrDefault();

        static (int, string, int) PlaceOf(HierarchyRow row) => (row.Depth, row.Node.Path, row.Node.Where.Line);
    }

    /// <summary>Lets go of every row's place but the top symbol's, which its other direction starts from too, or of that as well.</summary>
    private void Unplace(bool top = true)
    {
        foreach (HierarchyRow row in placed.Values.SelectMany(there => there))
        {
            if (top || row.Node != root)
            {
                row.Node.Detach();
            }
        }
        placed.Clear();
    }

    /// <summary>Lets go of the hierarchy shown: the folder its symbols are in is left.</summary>
    public void LetGo()
    {
        expansions++;
        Unplace();
        root = null;
        directions = null;
        rows.Clear();
        MutedText.Say(summary, null);
        bar.IsVisible = false;
        placeholder.IsVisible = true;
    }

    /// <summary>Switches the tree's direction, opening it again from the top.</summary>
    public async Task ChooseAsync(bool first)
    {
        expansions++;
        ways.Choice = first;
        if (root is null)
        {
            return;
        }
        MutedText.Say(summary, directions is { } going ? (first ? going.First : going.Second).Without : null);
        Unplace(top: false);
        rows.Clear();
        HierarchyRow top = new(root, 0);
        Place(top);
        rows.Add(top);
        list.SelectedIndex = 0;
        await ExpandAsync(top);
    }

    /// <summary>Opens a row, asking for its next level the first time; asked again while that level is on its way, it
    /// waits for that opening, so the level comes once.</summary>
    public async Task ExpandAsync(HierarchyRow row)
    {
        if (row.Opening is { } opening)
        {
            await opening;
            return;
        }
        if (row.IsExpanded || directions is not { } ways)
        {
            return;
        }
        Task opened = OpenAsync(row, IsFirst ? ways.First : ways.Second);
        row.Opening = opened;
        try
        {
            await opened;
        }
        finally
        {
            row.Opening = null;
        }
    }

    /// <summary>A row's next level, asked for once, shown open under it while the row is still in the tree.</summary>
    private async Task OpenAsync(HierarchyRow row, HierarchyDirection way)
    {
        try
        {
            row.Children ??= await way.Load(row.Node.Item);
        }
        catch (LanguageServerFailed failed)
        {
            // Opened empty, as a leaf is; the hierarchy shown again asks afresh.
            row.Children = [];
            if (!rows.Contains(row))
            {
                return;
            }
            Failed?.Invoke(this, ToolWindowWords.LevelUnlisted(way.Label, row.Node.Name, failed.Why));
        }
        if (!rows.Contains(row))
        {
            // Come for a hierarchy no longer shown: nothing is to follow it.
            foreach (HierarchyNode late in row.Children)
            {
                late.Detach();
            }
            return;
        }
        foreach (HierarchyRow below in row.Below ?? [])
        {
            Place(below);
        }
        row.IsExpanded = true;
        rows.Open(row, TreeRows<HierarchyRow>.Shown(row.Below ?? [], r => r.Below));
        Choose(row);
    }

    /// <summary>Opens every row down to <see cref="ExpandAllDepth"/> levels below the top, asking for each level not yet
    /// listed, a level at a time: a call hierarchy goes on without end where a method calls itself. Stopped, or the tree
    /// closed or another shown meanwhile, it asks for no more levels, those come staying open.</summary>
    public async Task ExpandAllAsync(CancellationToken stop)
    {
        int mine = ++expansions;
        object? chosen = list.SelectedItem;
        for (int depth = 0; depth < ExpandAllDepth; depth++)
        {
            foreach (HierarchyRow row in rows.Where(r => r.Depth == depth && r.Expands && !r.IsExpanded).ToList())
            {
                if (stop.IsCancellationRequested)
                {
                    break;
                }
                await ExpandAsync(row);
                if (mine != expansions)
                {
                    return;
                }
            }
        }
        list.SelectedItem = chosen is HierarchyRow kept && rows.Contains(kept) ? kept : rows.FirstOrDefault();
    }

    /// <summary>Closes every row below the top, so none opens again with its own rows open.</summary>
    public void CollapseAll()
    {
        expansions++;
        if (rows.FirstOrDefault() is not { } top)
        {
            return;
        }
        foreach (HierarchyRow row in rows.Reverse().Where(r => r != top && r.IsExpanded).ToList())
        {
            Collapse(row);
        }
        foreach (HierarchyRow hidden in Every(top.Below ?? []).Where(r => r.IsExpanded))
        {
            hidden.IsExpanded = false;
        }
        Choose(top);
    }

    public void Collapse(HierarchyRow row)
    {
        if (!row.IsExpanded || !rows.Contains(row))
        {
            return;
        }
        row.IsExpanded = false;
        rows.Close(row);
        Choose(row);
    }

    /// <summary>Opens a row, or closes it, as a click on its chevron does.</summary>
    public void Toggle(HierarchyRow row)
    {
        if (row.IsExpanded)
        {
            Collapse(row);
        }
        else
        {
            IdeErrors.Observe(ExpandAsync(row));
        }
    }

    /// <summary>A row opened or closed is the one chosen.</summary>
    private void Choose(HierarchyRow row) => list.SelectedItem = row;

    /// <summary>What tells the files listed apart from others of their names, worked out again once rows have come.</summary>
    private IReadOnlyDictionary<string, string>? apart;

    private IReadOnlyDictionary<string, string> Apart() => apart ??= NamesApart.OfEach(rows.Select(r => r.Node.Path).Distinct(StringComparer.Ordinal), null);

    /// <summary>Rows came or went: those in view are named by what stands beside them now.</summary>
    private void NameAgain()
    {
        IReadOnlyDictionary<string, string>? was = apart;
        apart = null;
        if (was is not null && !(was.Count == Apart().Count && was.All(told => apart!.GetValueOrDefault(told.Key) == told.Value)))
        {
            ReusedRows.ShowAgain(list);
        }
    }

    /// <summary>A row for whichever symbol the list hands its container: its chevron, name, where it is (its file and line,
    /// which tell two calls from one caller apart) and what it is in; narrowed, what it is in gives way first, then the name,
    /// its place kept whole.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<HierarchyRow>(Toggle);
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock place = ListRow.BesideText();
        ShrinkingRow.SetKeepsWidth(place, true);
        TextBlock detail = ListRow.BesideText();
        SymbolBadge badge = SymbolBadge.Of();
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { chevron, badge.Badge, name, place, detail } };
        return line.Showing<HierarchyRow>(row =>
        {
            line.Margin = ListRow.Indent(row.Depth);
            chevron.Expands = row.Expands;
            chevron.IsOpen = row.IsExpanded;
            badge.Show(KindBadges.Of(row.Node.Item.Kind));
            ShownWords.Set(name, TextBlock.TextProperty, row.Node.Name);
            name.Classes.Set(StyleClasses.Strong, row.Depth == 0);
            ShownWords.Set(place, TextBlock.TextProperty, Navigation.FilePlace.Of(row.Node.Path, row.Node.Where.Line, Apart()));
            detail.Text = row.Node.Item.Detail;
            detail.IsVisible = !string.IsNullOrEmpty(row.Node.Item.Detail);
        });
    }
}
