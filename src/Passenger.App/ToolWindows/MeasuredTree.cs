using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>A row of a measured tree (<see cref="MeasuredTree{TNode}"/>): a node at its depth, open or not, the rows under it
/// made the first time they are asked for, as the filter and the order leave them.</summary>
public sealed class MeasuredRow<TNode> : Observable, ITreeRow
    where TNode : class
{
    private readonly MeasuredTree<TNode> tree;

    /// <summary>The words the rows under it are still to fit: none where it, or a row above it, fits them.</summary>
    private readonly string[] words;
    private List<MeasuredRow<TNode>>? below;
    private bool expanded;

    internal MeasuredRow(MeasuredTree<TNode> tree, TNode node, int depth, string[] words)
    {
        this.tree = tree;
        this.words = words;
        Node = node;
        Depth = depth;
    }

    public TNode Node { get; }

    public int Depth { get; }

    /// <summary>The rows under it, made the first time they are asked for.</summary>
    internal IReadOnlyList<MeasuredRow<TNode>> Below => below ??= tree.Level(tree.ChildrenOf(Node), Depth + 1, words);

    /// <summary>The rows under it made so far: none until they are first asked for.</summary>
    internal IReadOnlyList<MeasuredRow<TNode>> Made => below ?? [];

    public bool Expands => Below.Count > 0;

    public bool IsExpanded
    {
        get => expanded;
        internal set => Set(ref expanded, value);
    }
}

/// <summary>What a measured tree's rows show beside their columns (<see cref="MeasuredTree{TNode}"/>), each none where the
/// tree's rows show no such thing.</summary>
public sealed record TreeLook<TNode>
    where TNode : class
{
    /// <summary>What the filter reads of a node (the names above it before its own); its name's words where none is given.</summary>
    public Func<TNode, string>? FullName { get; init; }

    /// <summary>A node's kind, as a badge before its name.</summary>
    public Func<TNode, BadgeKind?>? Badge { get; init; }

    /// <summary>How many of the first characters of a node's name are strong (a root's kind before what it names).</summary>
    public Func<TNode, int>? StrongBefore { get; init; }

    /// <summary>Whether the top rows' names are strong (a thread, a kind of work, an operation).</summary>
    public bool TopStrong { get; init; }

    /// <summary>Muted words after a node's name (where it is), at the caption's size as every row's detail beside its name
    /// (<see cref="ListRow.BesideText"/>), which give way first.</summary>
    public Func<TNode, Words?>? Detail { get; init; }

    /// <summary>What a node's name says in its tip, past its name cut short.</summary>
    public Func<TNode, Words?>? Tip { get; init; }

    /// <summary>A row's Enter and double click: false where its node stands for nothing to go to.</summary>
    public Func<MeasuredRow<TNode>, bool>? Open { get; init; }

    /// <summary>The window's items for a chosen node, at the head of its menu, before Copy.</summary>
    public Func<TNode, IReadOnlyList<Control>>? Menu { get; init; }

    /// <summary>The least the name's column keeps, the table scrolling sideways past it where its place is narrower than its
    /// columns (<see cref="ColumnTitles.Across(ListBox, double)"/>), each column as wide as its title in any language; none
    /// for a table as wide as its place, whose columns keep the widths declared, a title cut short whole in its tip.</summary>
    public double NameLeast { get; init; }

    /// <summary>The order the rows stand in until a title is pressed: a column (0 the name), and whether the most comes first;
    /// <see cref="AsGiven"/> for the nodes' own order (the heaviest first, as the profiler gives them).</summary>
    public (int Column, bool Descending) Order { get; init; }

    /// <summary>How the table is named for a screen reader.</summary>
    public Words? Named { get; init; }

    /// <summary>The order of the nodes as given, until a title is pressed.</summary>
    public static (int Column, bool Descending) AsGiven => (-1, false);
}

/// <summary>The one tree with columns (Coverage, Code Metrics, the profiler's trees): a <see cref="TreeList"/> of nodes under
/// <see cref="ColumnTitles"/> laid from the columns declared as a table's are (<see cref="TableColumn{T}"/>), the name's first,
/// each number at its column's right in the code's face, every column as wide as its title where the table scrolls sideways. Its rows are
/// listed one way: with words typed in its filter, the rows whose full name holds every one, in any case, each with every
/// row under it, and the rows holding them opened down to them; each level in the order of the column chosen, a number's
/// the most first, a name's from A (a title's click, again for the other way, its title showing the arrow), ties by name; a row open kept open as the rows are listed again, one
/// a filter left out too, a lone top row opened, and a row the tree leads with (a sum of every project) listed while nothing
/// narrows it. The row chosen stays chosen while its node is listed; Copy writes its cells between tabs; every row opens
/// or closes at once (<see cref="ExpandAll"/>, <see cref="CollapseAll"/>).</summary>
public sealed class MeasuredTree<TNode>
    where TNode : class
{
    private readonly IReadOnlyList<TableColumn<TNode>> columns;
    private readonly Func<TNode, IReadOnlyList<TNode>> children;
    private readonly TreeLook<TNode> look;
    private Control? table;

    /// <summary>The rows made, each laid in the titles' columns again as the titles widen them.</summary>
    private readonly List<Grid> made = [];

    /// <summary>Whether a node holds a node the words fit, as read for the words listed.</summary>
    private readonly Dictionary<TNode, bool> holds = new(ReferenceEqualityComparer.Instance);
    private IReadOnlyList<TNode> nodes = [];
    private MeasuredRow<TNode>? first;
    private List<MeasuredRow<TNode>> top = [];

    /// <summary>The nodes open, as their rows last stood: a row a listing leaves out keeps whether it was open.</summary>
    private readonly HashSet<TNode> open = new(ReferenceEqualityComparer.Instance);
    private string[] words = [];

    /// <summary>A tree of nodes, each with its <paramref name="children"/>, in <paramref name="columns"/>: the first its name,
    /// the rest numbers of the widths declared (<see cref="TableColumn{T}.Width"/>), sorted by their values.</summary>
    public MeasuredTree(IReadOnlyList<TableColumn<TNode>> columns, Func<TNode, IReadOnlyList<TNode>> children, TreeLook<TNode>? look = null)
    {
        this.columns = columns;
        this.children = children;
        this.look = look ?? new TreeLook<TNode>();
        Order = this.look.Order;
        List = new TreeList { Classes = { StyleClasses.Tree }, ItemsSource = Rows };
        ShownWords.Set(List, AutomationProperties.NameProperty, this.look.Named);
        ColumnTitles titles = ColumnTitles.OfNumbers([(columns[0].Title, 0), .. columns.Skip(1).Select(column => (column.Title, column.Width))])
            .Tips(column => columns[column].Tip).Sorting(Sort);
        // Titles widen to their words only where the table scrolls sideways; held to its place, the name keeps the room.
        Titles = this.look.NameLeast > 0 ? titles.Fitting(Widened) : titles;
        Titles.SortedBy(Order.Column, Order.Descending);
        ReusedRows.Use(List, MakeRow);
        // Rows fill the list's width, so their columns line up under the titles.
        List.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) },
        });
        // Copy's keys go on past the window's keymap to the list, as an editor's own action's do.
        TreeKeys.Attach<MeasuredRow<TNode>>(List, Toggle, row => this.look.Open?.Invoke(row) == true,
            new ListActs { Keys = e => AppActions.Presses(EditorActions.Copy, e) && Chosen is { } chosen && CopyFrom(chosen) });
        ListMenus.Attach(List, () => Chosen is not { } chosen ? [] :
        [
            .. this.look.Menu?.Invoke(chosen) ?? [],
            ListMenus.Keyed(TableWords.Copy, EditorActions.Copy, () => CopyFrom(chosen)),
        ]);
        MeasuredTrees.Copies.AddOrUpdate(List, () => Chosen is { } chosen ? Copied(chosen) : null);
        // Its rows' words are said in the language in force, which may change while it shows them.
        List.AttachedToVisualTree += (_, _) => UiLanguage.Changed += SayAgain;
        List.DetachedFromVisualTree += (_, _) => UiLanguage.Changed -= SayAgain;
    }

    /// <summary>The tree's rows.</summary>
    public TreeList List { get; }

    /// <summary>The titles over the rows, which sort them.</summary>
    public ColumnTitles Titles { get; }

    /// <summary>The titles over the rows, scrolled sideways where the look asks it: what the window lays out, made as first
    /// asked, as a window laying out the titles and rows apart (a Frames page's band over them) asks for none.</summary>
    public Control Table => table ??= look.NameLeast > 0 ? Titles.Across(List, look.NameLeast) : new DockPanel { Children = { Titles, List } };

    /// <summary>The rows listed, as the filter, the order and the rows opened leave them.</summary>
    public TreeRows<MeasuredRow<TNode>> Rows { get; } = [];

    /// <summary>The column the rows are ordered by (0 the name), and whether the most comes first.</summary>
    public (int Column, bool Descending) Order { get; private set; }

    /// <summary>Whether the tree lists no node: none to list, or none the filter fits.</summary>
    public bool IsEmpty => top.Count == 0;

    /// <summary>Raised each time the rows are listed again: by the filter, the order or a new tree.</summary>
    public event EventHandler? Listed;

    /// <summary>The chosen row's node, or null.</summary>
    public TNode? Chosen => List.SelectedItem is MeasuredRow<TNode> row ? row.Node : null;

    /// <summary>Lists a tree's top nodes, after a node it leads with, if any: the same nodes as they stood, others none open
    /// but a lone one.</summary>
    public void Show(IReadOnlyList<TNode> shown, TNode? leading = null)
    {
        if (!ReferenceEquals(shown, nodes))
        {
            top = [];
            open.Clear();
        }
        nodes = shown;
        first = leading is null ? null : new MeasuredRow<TNode>(this, leading, 0, []);
        ListAgain();
    }

    /// <summary>Lists the rows the filter's words fit (every row for none), those open open again.</summary>
    public void Filter(string text)
    {
        words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        ListAgain();
    }

    /// <summary>Orders the rows by a column, as its title's click does: a number's the most first, a name's from A, as the
    /// grid's titles sort; again by the same one the other way. Its title shows the arrow.</summary>
    public void Sort(int column)
    {
        Order = Order.Column == column ? (column, !Order.Descending) : (column, columns[column].Number);
        Titles.SortedBy(Order.Column, Order.Descending);
        ListAgain();
    }

    /// <summary>Opens or closes a row, as a click on its chevron does.</summary>
    public void Toggle(MeasuredRow<TNode> row)
    {
        if (row.IsExpanded || row.Expands)
        {
            row.IsExpanded = !row.IsExpanded;
            Rows.Follow(row, () => TreeRows<MeasuredRow<TNode>>.Shown(row.Below, r => r.Below));
        }
    }

    /// <summary>Every row opened, at every depth.</summary>
    public void ExpandAll()
    {
        Stack<MeasuredRow<TNode>> left = new(top);
        while (left.TryPop(out MeasuredRow<TNode>? row))
        {
            row.IsExpanded = row.Expands;
            foreach (MeasuredRow<TNode> under in row.Below)
            {
                left.Push(under);
            }
        }
        Relist();
    }

    /// <summary>Every row closed, at every depth: the top row holding the row chosen chosen in its place, with the keys where
    /// the tree had them.</summary>
    public void CollapseAll()
    {
        MeasuredRow<TNode>? holder = Chosen is { } chosen ? top.FirstOrDefault(row => Reaches(row, chosen)) : null;
        bool keys = List.IsKeyboardFocusWithin;
        foreach (MeasuredRow<TNode> row in Every())
        {
            row.IsExpanded = false;
        }
        Relist();
        if (holder is not null && List.SelectedItem is null)
        {
            List.SelectedItem = holder;
            if (keys)
            {
                ListKeys.Hold(List);
            }
        }
    }

    /// <summary>Whether a row is a node's or holds it among the rows made under it.</summary>
    private static bool Reaches(MeasuredRow<TNode> row, TNode node) => ReferenceEquals(row.Node, node) || row.Made.Any(under => Reaches(under, node));

    /// <summary>The nodes of <paramref name="path"/>, from a top node down, opened down to its last, which is chosen and
    /// brought into sight; as far as the rows listed reach.</summary>
    public void Reveal(IReadOnlyList<TNode> path) => Choose(Walk(path, openLast: false));

    /// <summary>Every node of <paramref name="path"/>, from a top node down, opened, its last too where it opens; as far as
    /// the rows listed reach: the last row reached, or null.</summary>
    public MeasuredRow<TNode>? Open(IReadOnlyList<TNode> path) => Walk(path, openLast: true);

    /// <summary>Chooses a row and brings it into sight; none chosen for null.</summary>
    public void Choose(MeasuredRow<TNode>? row)
    {
        List.SelectedItem = row;
        if (row is not null)
        {
            List.ScrollIntoView(row);
        }
    }

    private MeasuredRow<TNode>? Walk(IReadOnlyList<TNode> path, bool openLast)
    {
        IReadOnlyList<MeasuredRow<TNode>> level = top;
        MeasuredRow<TNode>? row = null;
        foreach (TNode node in path)
        {
            if (row is { IsExpanded: false })
            {
                Toggle(row);
            }
            if (level.FirstOrDefault(r => ReferenceEquals(r.Node, node)) is not { } next)
            {
                break;
            }
            row = next;
            level = next.Below;
        }
        if (openLast && row is { IsExpanded: false, Expands: true })
        {
            Toggle(row);
        }
        return row;
    }

    private bool CopyFrom(TNode node)
    {
        IdeErrors.Observe(ClipboardText.CopyAsync(List, Copied(node)));
        return true;
    }

    /// <summary>A node's cells as Copy writes them: their words between tabs.</summary>
    public string Copied(TNode node) => string.Join('\t', columns.Select(column => column.Text(node)));

    internal IReadOnlyList<TNode> ChildrenOf(TNode node) => children(node);

    /// <summary>A level's rows in order, those the words leave: a node whose full name holds every word, with every row under
    /// it, and a node holding such a node, opened down to it; a node open before open again.</summary>
    internal List<MeasuredRow<TNode>> Level(IReadOnlyList<TNode> level, int depth, string[] narrowing)
    {
        List<MeasuredRow<TNode>> listed = [];
        foreach (TNode node in Ordered(level))
        {
            bool fits = Fits(node, narrowing);
            if (!fits && !Holds(node, narrowing))
            {
                continue;
            }
            MeasuredRow<TNode> row = new(this, node, depth, fits ? [] : narrowing);
            row.IsExpanded = (!fits || open.Contains(node)) && row.Expands;
            listed.Add(row);
        }
        return listed;
    }

    private string Name(TNode node) => columns[0].Text(node);

    private string FullName(TNode node) => look.FullName?.Invoke(node) ?? Name(node);

    private bool Fits(TNode node, string[] narrowing) => narrowing.All(word => FullName(node).Contains(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a node holds a node the words fit, each node read once for the words listed.</summary>
    private bool Holds(TNode node, string[] narrowing)
    {
        if (!holds.TryGetValue(node, out bool held))
        {
            held = children(node).Any(child => Fits(child, narrowing) || Holds(child, narrowing));
            holds[node] = held;
        }
        return held;
    }

    /// <summary>A level in the order chosen: by a column's numbers, ties by name, or by its words as the person's language
    /// sorts them.</summary>
    private IEnumerable<TNode> Ordered(IReadOnlyList<TNode> level)
    {
        if (Order.Column < 0)
        {
            return level;
        }
        TableColumn<TNode> by = columns[Math.Min(Order.Column, columns.Count - 1)];
        if (by.Value is not { } value)
        {
            return Order.Descending ? level.OrderByDescending(by.Text, Collation.Shown) : level.OrderBy(by.Text, Collation.Shown);
        }
        IOrderedEnumerable<TNode> sorted = Order.Descending ? level.OrderByDescending(value) : level.OrderBy(value);
        return sorted.ThenBy(Name, Collation.Shown);
    }

    /// <summary>The rows made again from the top for the words and the order, those open before open again, a lone one open.</summary>
    private void ListAgain()
    {
        foreach (MeasuredRow<TNode> row in Every())
        {
            if (row.IsExpanded)
            {
                open.Add(row.Node);
            }
            else
            {
                open.Remove(row.Node);
            }
        }
        holds.Clear();
        top = Level(nodes, 0, words);
        if (top is [{ Expands: true } lone])
        {
            lone.IsExpanded = true;
        }
        Relist();
        Listed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The rows listed again in the language now in force, as they stood.</summary>
    private void SayAgain(object? sender, EventArgs e) => ListAgain();

    /// <summary>The rows shown again from the top, each open row's under it, the node chosen chosen again.</summary>
    private void Relist()
    {
        TNode? chosen = Chosen;
        IEnumerable<MeasuredRow<TNode>> shown = TreeRows<MeasuredRow<TNode>>.Shown(top, row => row.Below);
        Rows.Show(first is { } leading && words.Length == 0 ? [leading, .. shown] : [.. shown]);
        List.SelectedItem = chosen is null ? null : Rows.FirstOrDefault(row => ReferenceEquals(row.Node, chosen));
    }

    /// <summary>Every row made so far, at every depth.</summary>
    private IEnumerable<MeasuredRow<TNode>> Every()
    {
        Stack<MeasuredRow<TNode>> left = new(top);
        while (left.TryPop(out MeasuredRow<TNode>? row))
        {
            yield return row;
            foreach (MeasuredRow<TNode> under in row.Made)
            {
                left.Push(under);
            }
        }
    }

    /// <summary>Each row made laid again in the columns the titles widened to fit their words.</summary>
    private void Widened(string laid)
    {
        foreach (Grid row in made)
        {
            row.ColumnDefinitions = new ColumnDefinitions(laid);
        }
    }

    /// <summary>A row for whichever node the list hands its container: its chevron, badge and name (its type and namespace
    /// muted before its own, as a method's), cut short where the window is narrow, the words after it, and its numbers in
    /// their columns, each muted or strong as its column says.</summary>
    private Control MakeRow()
    {
        TableColumn<TNode> name = columns[0];
        RowExpander chevron = RowExpander.Of<MeasuredRow<TNode>>(Toggle);
        SymbolBadge? badge = look.Badge is null ? null : SymbolBadge.Of();
        // One label, its leading part a run of its own: cut anywhere, it ends in an ellipsis and tips its whole words.
        TextBlock own = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        Avalonia.Controls.Documents.Run before = new();
        Avalonia.Controls.Documents.Run after = new();
        TextBlock? detail = look.Detail is null ? null : ListRow.BesideText();
        ShrinkingRow named = new() { Children = { chevron } };
        if (badge is not null)
        {
            named.Children.Add(badge.Badge);
        }
        named.Children.Add(own);
        if (detail is not null)
        {
            named.Children.Add(detail);
        }
        TextBlock[] numbers = [.. columns.Skip(1).Select(_ => ColumnTitles.Number())];
        Grid row = Titles.Row([named, .. numbers]);
        made.Add(row);
        return row.Showing<MeasuredRow<TNode>>(shown =>
        {
            TNode node = shown.Node;
            chevron.Expands = shown.Expands;
            chevron.IsOpen = shown.IsExpanded;
            named.Margin = ListRow.Indent(shown.Depth);
            badge?.Show(look.Badge!(node));
            string words = name.Text(node);
            int muted = Math.Clamp(name.MutedBefore?.Invoke(node) ?? 0, 0, words.Length);
            int strong = muted > 0 ? 0 : Math.Clamp(look.StrongBefore?.Invoke(node) ?? 0, 0, words.Length);
            bool ownStrong = name.Strong?.Invoke(node) == true || (look.TopStrong && shown.Depth == 0);
            bool ownMuted = name.Muted?.Invoke(node) == true;
            if (muted + strong == 0)
            {
                own.Inlines?.Clear();
                own.Text = words;
            }
            else
            {
                own.Text = null;
                before.Text = words[..(muted + strong)];
                before.Classes.Set(StyleClasses.Muted, muted > 0);
                before.Classes.Set(StyleClasses.Strong, strong > 0);
                after.Text = words[(muted + strong)..];
                after.Classes.Set(StyleClasses.Strong, ownStrong);
                after.Classes.Set(StyleClasses.Muted, ownMuted);
                own.Inlines ??= [];
                if (own.Inlines.Count != 2)
                {
                    own.Inlines.Clear();
                    own.Inlines.Add(before);
                    own.Inlines.Add(after);
                }
            }
            own.Classes.Set(StyleClasses.Strong, muted + strong == 0 && ownStrong);
            own.Classes.Set(StyleClasses.Muted, muted + strong == 0 && ownMuted);
            if (detail is not null)
            {
                ShownWords.Set(detail, TextBlock.TextProperty, look.Detail!(node));
            }
            ShownWords.Set(named, ToolTip.TipProperty, look.Tip?.Invoke(node));
            for (int i = 0; i < numbers.Length; i++)
            {
                TableColumn<TNode> column = columns[i + 1];
                numbers[i].Text = column.Text(node);
                numbers[i].Classes.Set(StyleClasses.Muted, column.Muted?.Invoke(node) == true);
                numbers[i].Classes.Set(StyleClasses.Strong, column.Strong?.Invoke(node) == true);
            }
        });
    }
}

/// <summary>Copy over a measured tree: the chosen row's cells between tabs, for the window's Copy wherever the tree has the keys.</summary>
public static class MeasuredTrees
{
    /// <summary>Each tree's list and what Copy writes of it now, null with no row chosen.</summary>
    internal static readonly ConditionalWeakTable<TreeList, Func<string?>> Copies = [];

    /// <summary>What Copy writes from the tree the keys are in, or null where they are in none or no row is chosen.</summary>
    public static string? CopiedFrom(Visual focused) =>
        focused.FindAncestorOfType<TreeList>(includeSelf: true) is { } list && Copies.TryGetValue(list, out Func<string?>? copied) ? copied() : null;
}
