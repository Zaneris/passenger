using Avalonia.Controls;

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

/// <summary>The rows of a tree of code measured by project, namespace, type and member, listed one way wherever such a tree
/// is (the Coverage and Code Metrics windows): with words typed in its filter, the rows whose full name holds every one, in
/// any case, each with every row under it, and the rows holding them opened down to them; each level in the order of the
/// column chosen, the least first (a title's click, again for the other way), ties by name; a row open kept open as the rows
/// are listed again, one a filter left out too, a lone project opened, and a row the tree leads with (a sum of every project)
/// listed while nothing narrows it. The row chosen stays chosen while its node is listed.</summary>
public sealed class MeasuredTree<TNode>
    where TNode : class
{
    private readonly ListBox list;
    private readonly Func<TNode, IReadOnlyList<TNode>> children;
    private readonly Func<TNode, string> name;
    private readonly Func<TNode, string> fullName;
    private readonly Func<TNode, int, double?> value;

    /// <summary>Whether a node holds a node the words fit, as read for the words listed.</summary>
    private readonly Dictionary<TNode, bool> holds = new(ReferenceEqualityComparer.Instance);
    private IReadOnlyList<TNode> nodes = [];
    private MeasuredRow<TNode>? first;
    private List<MeasuredRow<TNode>> top = [];

    /// <summary>The nodes open, as their rows last stood: a row a listing leaves out keeps whether it was open.</summary>
    private readonly HashSet<TNode> open = new(ReferenceEqualityComparer.Instance);
    private string[] words = [];

    /// <summary>A tree listed in <paramref name="list"/>: each node's <paramref name="children"/>, the <paramref name="name"/> its
    /// row shows and sorts by, the <paramref name="fullName"/> its filter reads (the names above it before its own), and its
    /// <paramref name="value"/> in a column (from 1; the name's is 0).</summary>
    public MeasuredTree(ListBox list, Func<TNode, IReadOnlyList<TNode>> children, Func<TNode, string> name, Func<TNode, string> fullName,
        Func<TNode, int, double?> value)
    {
        this.list = list;
        this.children = children;
        this.name = name;
        this.fullName = fullName;
        this.value = value;
        list.ItemsSource = Rows;
    }

    /// <summary>The rows listed, as the filter, the order and the rows opened leave them.</summary>
    public TreeRows<MeasuredRow<TNode>> Rows { get; } = [];

    /// <summary>The column the rows are ordered by (0 the name), and whether the most comes first.</summary>
    public (int Column, bool Descending) Order { get; private set; }

    /// <summary>Whether the tree lists no node: none to list, or none the filter fits.</summary>
    public bool IsEmpty => top.Count == 0;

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
        List();
    }

    /// <summary>Lists the rows the filter's words fit (every row for none), those open open again.</summary>
    public void Filter(string text)
    {
        words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        List();
    }

    /// <summary>Orders the rows by a column, as its title's click does, the least first: again by the same one the other way.</summary>
    public void Sort(int column)
    {
        Order = (column, Order.Column == column && !Order.Descending);
        List();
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

    /// <summary>Every row closed, at every depth.</summary>
    public void CollapseAll()
    {
        foreach (MeasuredRow<TNode> row in Every())
        {
            row.IsExpanded = false;
        }
        Relist();
    }

    internal IReadOnlyList<TNode> ChildrenOf(TNode node) => children(node);

    /// <summary>A level's rows in order, those the words leave: a node whose full name holds every word, with every row under
    /// it, and a node holding such a node, opened down to it; a node open before open again.</summary>
    internal List<MeasuredRow<TNode>> Level(IReadOnlyList<TNode> level, int depth, string[] narrowing)
    {
        List<MeasuredRow<TNode>> made = [];
        foreach (TNode node in Ordered(level))
        {
            bool fits = Fits(node, narrowing);
            if (!fits && !Holds(node, narrowing))
            {
                continue;
            }
            MeasuredRow<TNode> row = new(this, node, depth, fits ? [] : narrowing);
            row.IsExpanded = (!fits || open.Contains(node)) && row.Expands;
            made.Add(row);
        }
        return made;
    }

    private bool Fits(TNode node, string[] narrowing) => narrowing.All(word => fullName(node).Contains(word, StringComparison.OrdinalIgnoreCase));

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

    private IEnumerable<TNode> Ordered(IReadOnlyList<TNode> level)
    {
        if (Order.Column == 0)
        {
            return Order.Descending ? level.OrderByDescending(name, StringComparer.OrdinalIgnoreCase) : level.OrderBy(name, StringComparer.OrdinalIgnoreCase);
        }
        int column = Order.Column;
        IOrderedEnumerable<TNode> sorted = Order.Descending ? level.OrderByDescending(node => value(node, column)) : level.OrderBy(node => value(node, column));
        return sorted.ThenBy(name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The rows made again from the top for the words and the order, those open before open again, a lone one open.</summary>
    private void List()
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
    }

    /// <summary>The rows shown again from the top, each open row's under it, the node chosen chosen again.</summary>
    private void Relist()
    {
        TNode? chosen = list.SelectedItem is MeasuredRow<TNode> was ? was.Node : null;
        IEnumerable<MeasuredRow<TNode>> shown = TreeRows<MeasuredRow<TNode>>.Shown(top, row => row.Below);
        Rows.Show(first is { } leading && words.Length == 0 ? [leading, .. shown] : [.. shown]);
        list.SelectedItem = chosen is null ? null : Rows.FirstOrDefault(row => ReferenceEquals(row.Node, chosen));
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
}
