using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>A tree as rows in reading order, each after its parent and before its children, with the stretch of the text
/// each spans, from a place to a place (or from a line to a line): a file's outline as a list shows it. Made in one pass
/// however deep the tree, from any thread. The innermost row holding a place is found by halving, then up through its
/// parents. Made again over an earlier outline, it keeps each row the earlier one had in its place where the two are
/// equal, and is the earlier one whole where nothing changed.</summary>
public sealed class Outline<T>
    where T : class
{
    public static readonly Outline<T> Empty = new([], [], ordered: true);

    private readonly T[] rows;
    private readonly Place[] places;

    /// <summary>Whether no row starts before the row above it, as a server lists a file's symbols: only then do the rows
    /// starting by a place come first, for halving to find.</summary>
    private readonly bool ordered;

    private Outline(T[] rows, Place[] places, bool ordered)
    {
        this.rows = rows;
        this.places = places;
        this.ordered = ordered;
    }

    public IReadOnlyList<T> Rows => rows;

    /// <summary>The rows of a tree, <paramref name="row"/> making each node's from it and its depth (0 at the top) with the
    /// first and last lines it spans, every place on them. A row equal to the one <paramref name="before"/> has in its place
    /// is that one.</summary>
    public static Outline<T> Of<TNode>(IReadOnlyList<TNode> roots, Func<TNode, IReadOnlyList<TNode>?> children,
        Func<TNode, int, (T Row, int First, int Last)> row, Outline<T>? before = null, CancellationToken cancel = default) =>
        Of(roots, children, (node, depth) =>
        {
            (T made, int first, int last) = row(node, depth);
            return (made, new TextPosition(first, 0), new TextPosition(last, int.MaxValue));
        }, before, cancel);

    /// <summary>The rows of a tree, <paramref name="row"/> making each node's from it and its depth (0 at the top) with the
    /// places it spans from and to. A row equal to the one <paramref name="before"/> has in its place is that one.</summary>
    public static Outline<T> Of<TNode>(IReadOnlyList<TNode> roots, Func<TNode, IReadOnlyList<TNode>?> children,
        Func<TNode, int, (T Row, TextPosition First, TextPosition Last)> row, Outline<T>? before = null, CancellationToken cancel = default)
    {
        List<T> made = [];
        List<Place> placed = [];
        bool ordered = true;
        int kept = 0;
        Stack<(IReadOnlyList<TNode> Nodes, int Next, int Parent)> levels = new();
        levels.Push((roots, 0, -1));
        while (levels.TryPop(out (IReadOnlyList<TNode> Nodes, int Next, int Parent) level))
        {
            if (level.Next == level.Nodes.Count)
            {
                continue;
            }
            levels.Push(level with { Next = level.Next + 1 });
            TNode node = level.Nodes[level.Next];
            (T one, TextPosition first, TextPosition last) = row(node, levels.Count - 1);
            int index = made.Count;
            if ((index & 4095) == 4095)
            {
                cancel.ThrowIfCancellationRequested();
            }
            if (before is not null && index < before.rows.Length && EqualityComparer<T>.Default.Equals(before.rows[index], one))
            {
                one = before.rows[index];
                kept++;
            }
            ordered &= index == 0 || placed[index - 1].First.CompareTo(first) <= 0;
            made.Add(one);
            placed.Add(new Place(level.Parent, first, last));
            if (children(node) is { Count: > 0 } under)
            {
                levels.Push((under, 0, index));
            }
        }
        if (before is not null && kept == before.rows.Length && kept == made.Count && CollectionsMarshal.AsSpan(placed).SequenceEqual(before.places))
        {
            return before;
        }
        return new Outline<T>([.. made], [.. placed], ordered);
    }

    /// <summary>The index of the innermost row whose stretch holds a place (its line and column), the last in reading
    /// order of those that do; -1 for none.</summary>
    public int InnermostAt(TextPosition at)
    {
        if (!ordered)
        {
            for (int i = rows.Length - 1; i >= 0; i--)
            {
                if (places[i].First.CompareTo(at) <= 0 && at.CompareTo(places[i].Last) <= 0)
                {
                    return i;
                }
            }
            return -1;
        }
        int low = Sorted.FirstAfter(places, static p => p.First, at);
        // Where rows nest, the innermost holding the place is the last to start by it or one of that row's parents.
        for (int i = low - 1; i >= 0; i = places[i].Parent)
        {
            if (at.CompareTo(places[i].Last) <= 0)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>The index of the row a row is under, -1 for one at the top.</summary>
    public int ParentOf(int index) => places[index].Parent;

    /// <summary>The indexes of the rows directly under a row (-1 for those at the top), in reading order: they follow it,
    /// before the first row that is not under it.</summary>
    public IReadOnlyList<int> ChildrenOf(int parent)
    {
        List<int> children = [];
        for (int i = parent + 1; i < rows.Length && (parent < 0 || Under(i, parent)); i++)
        {
            if (places[i].Parent == parent)
            {
                children.Add(i);
            }
        }
        return children;
    }

    /// <summary>Whether a row is under another, however deep.</summary>
    private bool Under(int row, int above)
    {
        for (int i = places[row].Parent; i >= 0; i = places[i].Parent)
        {
            if (i == above)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A row's parent's index (-1 at the top) and the places it spans from and to.</summary>
    private readonly record struct Place(int Parent, TextPosition First, TextPosition Last);
}
